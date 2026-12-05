// Shared container registry used by both Dev and Prod. Deploy once:
//   az deployment group create -g rg-couriertrack-shared -f infra/registry.bicep -p acrName=<globally-unique-name>
param acrName string
param location string = resourceGroup().location

resource acr 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: acrName
  location: location
  sku: { name: 'Basic' }
  properties: {
    adminUserEnabled: false   // apps pull with their managed identity (AcrPull), not an admin password
  }
}

output loginServer string = acr.properties.loginServer
