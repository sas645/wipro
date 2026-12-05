// CourierTrack: one environment (dev or prod) in one resource group.
//
//   az deployment group create -g rg-couriertrack-dev -f infra/main.bicep -p infra/main.dev.bicepparam
//
// Every app gets a system-assigned managed identity. Secrets go into Key Vault and are read through that
// identity; nothing secret is placed in app settings, GitHub or the repo.

targetScope = 'resourceGroup'

@allowed(['dev', 'prod'])
param env string
param location string = resourceGroup().location
@description('Short, globally unique, lowercase name prefix for the apps, e.g. ctdev7k2p')
@minLength(4)
@maxLength(13)
param prefix string = 'ct${env}${take(uniqueString(resourceGroup().id), 5)}'
@description('Shared registry created by registry.bicep')
param acrName string
param acrResourceGroup string
param imageTag string = 'latest'
param sqlAdminLogin string = 'ctadmin'
@secure()
param sqlAdminPassword string
@secure()
param jwtSigningKey string
@secure()
param internalApiKey string
param publisherEmail string
param publisherName string = 'CourierTrack'
@description('Feature flag: lets delivery agents upload a proof-of-delivery photo')
param proofOfDeliveryPhotoEnabled bool = true

var apps = ['web', 'gateway', 'shipment', 'tracking', 'notification', 'mcp']
var kvName = '${prefix}-kv'
var acrServer = '${acrName}${environment().suffixes.acrLoginServer}'
var appHost = '${prefix}-{0}.azurewebsites.net'
var roles = {
  kvSecretsUser: '4633458b-17de-408a-b874-0445c86b69e6'
  appConfigReader: '516239f1-63e1-4d78-a4de-a74fb236a071'
}

// ---------------------------------------------------------------- data

resource sql 'Microsoft.Sql/servers@2021-11-01' = {
  name: '${prefix}-sql'
  location: location
  properties: {
    administratorLogin: sqlAdminLogin
    administratorLoginPassword: sqlAdminPassword
    minimalTlsVersion: '1.2'
  }
}

resource sqlAllowAzure 'Microsoft.Sql/servers/firewallRules@2021-11-01' = {
  parent: sql
  name: 'AllowAzureServices'
  properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
}

// Database per service: the MVC app, Shipment, Tracking and Notification each own their data.
var databases = {
  'Sql-Web': 'CourierTrack'
  'Sql-Shipments': 'CourierTrack_Shipments'
  'Sql-Tracking': 'CourierTrack_Tracking'
  'Sql-Notification': 'CourierTrack_Notification'
}

resource dbs 'Microsoft.Sql/servers/databases@2021-11-01' = [for db in items(databases): {
  parent: sql
  name: db.value
  location: location
  sku: { name: 'Basic', tier: 'Basic' }
}]

resource redis 'Microsoft.Cache/redis@2023-08-01' = {
  name: '${prefix}-redis'
  location: location
  properties: {
    sku: { name: 'Basic', family: 'C', capacity: 0 }
    enableNonSslPort: false
    minimumTlsVersion: '1.2'
  }
}

resource storage 'Microsoft.Storage/storageAccounts@2023-01-01' = {
  name: '${prefix}st'
  location: location
  sku: { name: 'Standard_LRS' }
  kind: 'StorageV2'
  properties: {
    minimumTlsVersion: 'TLS1_2'
    allowBlobPublicAccess: false
    supportsHttpsTrafficOnly: true
  }
}

resource blobs 'Microsoft.Storage/storageAccounts/blobServices@2023-01-01' = {
  parent: storage
  name: 'default'
}

resource podContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-01-01' = {
  parent: blobs
  name: 'proof-of-delivery'
  properties: { publicAccess: 'None' }
}

// ---------------------------------------------------------------- messaging

resource bus 'Microsoft.ServiceBus/namespaces@2021-11-01' = {
  name: '${prefix}-bus'
  location: location
  sku: { name: 'Standard', tier: 'Standard' }   // topics need Standard
}

resource busRule 'Microsoft.ServiceBus/namespaces/AuthorizationRules@2021-11-01' existing = {
  parent: bus
  name: 'RootManageSharedAccessKey'
}

// ParcelScanned fans out to Tracking and Notification.
resource parcelEvents 'Microsoft.ServiceBus/namespaces/topics@2021-11-01' = {
  parent: bus
  name: 'parcel-events'
}

resource subs 'Microsoft.ServiceBus/namespaces/topics/subscriptions@2021-11-01' = [for name in ['tracking', 'notification']: {
  parent: parcelEvents
  name: name
  properties: { maxDeliveryCount: 10, deadLetteringOnMessageExpiration: true }
}]

// DeliveryFailed starts the Durable reschedule workflow in the Function App.
resource failedQueue 'Microsoft.ServiceBus/namespaces/queues@2021-11-01' = {
  parent: bus
  name: 'delivery-failed'
  properties: { maxDeliveryCount: 10, deadLetteringOnMessageExpiration: true }
}

// ---------------------------------------------------------------- secrets

resource kv 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: kvName
  location: location
  properties: {
    tenantId: subscription().tenantId
    sku: { family: 'A', name: 'standard' }
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 7
  }
}

var sqlPrefix = 'Server=tcp:${sql.properties.fullyQualifiedDomainName},1433;User ID=${sqlAdminLogin};Password=${sqlAdminPassword};Encrypt=True;MultipleActiveResultSets=True;Database='

// Names use "--" so the Key Vault config provider maps them to "Section:Key" (Jwt--Key -> Jwt:Key).
var sharedSecrets = {
  'Jwt--Key': jwtSigningKey
  'Internal--ApiKey': internalApiKey
  'Storage--ConnectionString': 'DefaultEndpointsProtocol=https;AccountName=${storage.name};AccountKey=${storage.listKeys().keys[0].value};EndpointSuffix=${environment().suffixes.storage}'
  'Redis--ConnectionString': '${redis.properties.hostName}:6380,password=${redis.listKeys().primaryKey},ssl=True,abortConnect=False'
  'ServiceBus--ConnectionString': busRule.listKeys().primaryConnectionString
}

resource shared 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = [for name in ['Jwt--Key', 'Internal--ApiKey', 'Storage--ConnectionString', 'Redis--ConnectionString', 'ServiceBus--ConnectionString']: {
  parent: kv
  name: name
  properties: { value: sharedSecrets[name] }
}]

// Per-service connection strings are pulled into app settings as Key Vault references (see below).
resource sqlSecrets 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = [for db in items(databases): {
  parent: kv
  name: db.key
  properties: { value: '${sqlPrefix}${db.value}' }
}]

// ---------------------------------------------------------------- shared settings + feature flags

resource appConfig 'Microsoft.AppConfiguration/configurationStores@2023-03-01' = {
  name: '${prefix}-appcs'
  location: location
  sku: { name: env == 'prod' ? 'standard' : 'free' }
}

var sharedSettings = {
  'CourierTrack:Jwt:Issuer': 'couriertrack'
  'CourierTrack:Jwt:Audience': 'couriertrack-api'
  'CourierTrack:Gateway:BaseUrl': 'https://${format(appHost, 'gateway')}'
}

resource settings 'Microsoft.AppConfiguration/configurationStores/keyValues@2023-03-01' = [for s in items(sharedSettings): {
  parent: appConfig
  name: s.key
  properties: { value: s.value }
}]

var flags = [
  { id: 'ProofOfDeliveryPhoto', description: 'Agents attach a photo when marking a parcel delivered', enabled: proofOfDeliveryPhotoEnabled }
  { id: 'UseMicroservices', description: 'Public tracking page reads through the API gateway', enabled: true }
]

resource featureFlags 'Microsoft.AppConfiguration/configurationStores/keyValues@2023-03-01' = [for f in flags: {
  parent: appConfig
  name: '.appconfig.featureflag~2F${f.id}'
  properties: {
    contentType: 'application/vnd.microsoft.appconfig.ff+json;charset=utf-8'
    value: string({ id: f.id, description: f.description, enabled: f.enabled, conditions: { client_filters: [] } })
  }
}]

// ---------------------------------------------------------------- apps

resource plan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: '${prefix}-plan'
  location: location
  kind: 'linux'
  sku: { name: env == 'prod' ? 'P0v3' : 'B1' }
  properties: { reserved: true }
}

var common = [
  { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
  { name: 'WEBSITES_PORT', value: '8080' }
  { name: 'KeyVault__Uri', value: kv.properties.vaultUri }
  { name: 'AppConfig__Endpoint', value: appConfig.properties.endpoint }
]

var perApp = {
  web: [
    { name: 'ConnectionStrings__CourierDb', value: '@Microsoft.KeyVault(VaultName=${kvName};SecretName=Sql-Web)' }
  ]
  gateway: [
    { name: 'Downstream__Shipment', value: format(appHost, 'shipment') }
    { name: 'Downstream__Tracking', value: format(appHost, 'tracking') }
    { name: 'Downstream__Notification', value: format(appHost, 'notification') }
    { name: 'Cors__Origins__0', value: 'https://${format(appHost, 'web')}' }
  ]
  shipment: [
    { name: 'ConnectionStrings__CourierDb', value: '@Microsoft.KeyVault(VaultName=${kvName};SecretName=Sql-Shipments)' }
  ]
  tracking: [
    { name: 'ConnectionStrings__TrackingDb', value: '@Microsoft.KeyVault(VaultName=${kvName};SecretName=Sql-Tracking)' }
    { name: 'ShipmentApi__BaseUrl', value: 'https://${format(appHost, 'shipment')}' }
  ]
  notification: [
    { name: 'ConnectionStrings__NotificationDb', value: '@Microsoft.KeyVault(VaultName=${kvName};SecretName=Sql-Notification)' }
  ]
  mcp: [
    { name: 'Gateway__BaseUrl', value: 'https://${format(appHost, 'gateway')}' }
  ]
}

resource sites 'Microsoft.Web/sites@2023-12-01' = [for app in apps: {
  name: '${prefix}-${app}'
  location: location
  kind: 'app,linux,container'
  identity: { type: 'SystemAssigned' }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    keyVaultReferenceIdentity: 'SystemAssigned'
    siteConfig: {
      linuxFxVersion: 'DOCKER|${acrServer}/couriertrack-${app}:${imageTag}'
      acrUseManagedIdentityCreds: true
      alwaysOn: true
      http20Enabled: true
      ftpsState: 'Disabled'
      minTlsVersion: '1.2'
      healthCheckPath: app == 'web' ? '/' : '/health'
      appSettings: concat(common, perApp[app])
    }
  }
}]

// Function App: timer sweep + Durable reschedule workflow. Shares the plan; Durable state lives in storage.
resource func 'Microsoft.Web/sites@2023-12-01' = {
  name: '${prefix}-func'
  location: location
  kind: 'functionapp,linux'
  identity: { type: 'SystemAssigned' }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    keyVaultReferenceIdentity: 'SystemAssigned'
    siteConfig: {
      linuxFxVersion: 'DOTNET-ISOLATED|10.0'
      alwaysOn: true
      ftpsState: 'Disabled'
      minTlsVersion: '1.2'
      appSettings: [
        { name: 'FUNCTIONS_EXTENSION_VERSION', value: '~4' }
        { name: 'FUNCTIONS_WORKER_RUNTIME', value: 'dotnet-isolated' }
        { name: 'AzureWebJobsStorage', value: '@Microsoft.KeyVault(VaultName=${kvName};SecretName=Storage--ConnectionString)' }
        { name: 'ServiceBus', value: '@Microsoft.KeyVault(VaultName=${kvName};SecretName=ServiceBus--ConnectionString)' }
        { name: 'Internal__ApiKey', value: '@Microsoft.KeyVault(VaultName=${kvName};SecretName=Internal--ApiKey)' }
        { name: 'ShipmentApi__BaseUrl', value: 'https://${format(appHost, 'shipment')}' }
      ]
    }
  }
}

// ---------------------------------------------------------------- identity: least privilege

resource kvAccess 'Microsoft.Authorization/roleAssignments@2022-04-01' = [for (app, i) in apps: {
  name: guid(kv.id, app, roles.kvSecretsUser)
  scope: kv
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.kvSecretsUser)
    principalId: sites[i].identity.principalId
    principalType: 'ServicePrincipal'
  }
}]

resource kvAccessFunc 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(kv.id, 'func', roles.kvSecretsUser)
  scope: kv
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.kvSecretsUser)
    principalId: func.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource appConfigAccess 'Microsoft.Authorization/roleAssignments@2022-04-01' = [for (app, i) in apps: {
  name: guid(appConfig.id, app, roles.appConfigReader)
  scope: appConfig
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.appConfigReader)
    principalId: sites[i].identity.principalId
    principalType: 'ServicePrincipal'
  }
}]

module acrPull 'modules/acr-pull.bicep' = {
  name: 'acr-pull-${env}'
  scope: resourceGroup(acrResourceGroup)
  params: {
    acrName: acrName
    principalIds: [for (app, i) in apps: sites[i].identity.principalId]
  }
}

// ---------------------------------------------------------------- API Management

resource apim 'Microsoft.ApiManagement/service@2022-08-01' = {
  name: '${prefix}-apim'
  location: location
  sku: { name: 'Consumption', capacity: 0 }
  properties: { publisherEmail: publisherEmail, publisherName: publisherName }
}

resource api 'Microsoft.ApiManagement/service/apis@2022-08-01' = {
  parent: apim
  name: 'couriertrack'
  properties: {
    displayName: 'CourierTrack API'
    path: 'couriertrack'
    protocols: ['https']
    serviceUrl: 'https://${format(appHost, 'gateway')}'
    subscriptionRequired: true
  }
}

resource apiPolicy 'Microsoft.ApiManagement/service/apis/policies@2022-08-01' = {
  parent: api
  name: 'policy'
  properties: { format: 'rawxml', value: loadTextContent('apim-policy.xml') }
}

var operations = [
  { name: 'token', method: 'POST', url: '/auth/token', display: 'Get a JWT' }
  { name: 'quote', method: 'POST', url: '/shipments/quote', display: 'Price a shipment' }
  { name: 'book', method: 'POST', url: '/shipments', display: 'Book a shipment' }
  { name: 'mine', method: 'GET', url: '/shipments/mine', display: 'My shipments' }
  { name: 'reschedule', method: 'POST', url: '/shipments/{awb}/reschedule', display: 'Reschedule delivery' }
  { name: 'track', method: 'GET', url: '/tracking/{awb}', display: 'Track by AWB' }
  { name: 'scan', method: 'POST', url: '/scans', display: 'Record a hub scan' }
  { name: 'attempt', method: 'POST', url: '/deliveries/{awb}/attempts', display: 'Record a delivery attempt' }
  { name: 'notifications', method: 'GET', url: '/notifications/{awb}', display: 'Notifications for a parcel' }
]

resource ops 'Microsoft.ApiManagement/service/apis/operations@2022-08-01' = [for op in operations: {
  parent: api
  name: op.name
  properties: {
    displayName: op.display
    method: op.method
    urlTemplate: op.url
    templateParameters: contains(op.url, '{awb}') ? [{ name: 'awb', type: 'string', required: true }] : []
  }
}]

// ---------------------------------------------------------------- outputs (no secrets)

output appPrefix string = prefix
output webUrl string = 'https://${format(appHost, 'web')}'
output gatewayUrl string = 'https://${format(appHost, 'gateway')}'
output mcpUrl string = 'https://${format(appHost, 'mcp')}/mcp'
output apimUrl string = '${apim.properties.gatewayUrl}/couriertrack'
output keyVaultUri string = kv.properties.vaultUri
output appConfigEndpoint string = appConfig.properties.endpoint
