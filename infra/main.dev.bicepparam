using 'main.bicep'

// Secrets come from environment variables set by scripts/provision.ps1, never from this file.
param env = 'dev'
param acrName = readEnvironmentVariable('ACR_NAME')
param acrResourceGroup = 'rg-couriertrack-shared'
param publisherEmail = readEnvironmentVariable('APIM_PUBLISHER_EMAIL')
param sqlAdminPassword = readEnvironmentVariable('SQL_ADMIN_PASSWORD')
param jwtSigningKey = readEnvironmentVariable('JWT_SIGNING_KEY')
param internalApiKey = readEnvironmentVariable('INTERNAL_API_KEY')
param proofOfDeliveryPhotoEnabled = true
