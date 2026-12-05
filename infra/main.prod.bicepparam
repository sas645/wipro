using 'main.bicep'

// Prod starts with the photo upload switched off; turn it on in App Configuration when ready.
param env = 'prod'
param acrName = readEnvironmentVariable('ACR_NAME')
param acrResourceGroup = 'rg-couriertrack-shared'
param publisherEmail = readEnvironmentVariable('APIM_PUBLISHER_EMAIL')
param sqlAdminPassword = readEnvironmentVariable('SQL_ADMIN_PASSWORD')
param jwtSigningKey = readEnvironmentVariable('JWT_SIGNING_KEY')
param internalApiKey = readEnvironmentVariable('INTERNAL_API_KEY')
param proofOfDeliveryPhotoEnabled = false
