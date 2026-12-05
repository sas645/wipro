<#
  One-time Azure setup for CourierTrack (needs Azure CLI and an Azure subscription).

    ./scripts/provision.ps1 -AcrName couriertrackacr123 -PublisherEmail you@example.com -Location centralindia

  Creates: shared registry, dev and prod environments (infra/main.bicep), and prints the values
  to store as GitHub repository variables for the CD workflow.
  Generated secrets go straight into Key Vault through the deployment; they are not printed or saved.
#>
param(
    [Parameter(Mandatory)] [string] $AcrName,
    [Parameter(Mandatory)] [string] $PublisherEmail,
    [string] $Location = 'centralindia'
)
$ErrorActionPreference = 'Stop'

function New-Secret([int] $bytes = 48) {
    $b = [byte[]]::new($bytes); [Security.Cryptography.RandomNumberGenerator]::Fill($b)
    [Convert]::ToBase64String($b)
}

az group create -n rg-couriertrack-shared -l $Location -o none
az deployment group create -g rg-couriertrack-shared -f infra/registry.bicep -p acrName=$AcrName -o none

$env:ACR_NAME = $AcrName
$env:APIM_PUBLISHER_EMAIL = $PublisherEmail

foreach ($stage in 'dev', 'prod') {
    $env:SQL_ADMIN_PASSWORD = "Ct!" + (New-Secret 18)
    $env:JWT_SIGNING_KEY = New-Secret
    $env:INTERNAL_API_KEY = New-Secret 32
    az group create -n "rg-couriertrack-$stage" -l $Location -o none
    $prefix = az deployment group create -g "rg-couriertrack-$stage" -f infra/main.bicep `
        -p "infra/main.$stage.bicepparam" --query properties.outputs.appPrefix.value -o tsv
    Write-Host "$stage app prefix: $prefix"
}

Remove-Item Env:SQL_ADMIN_PASSWORD, Env:JWT_SIGNING_KEY, Env:INTERNAL_API_KEY
Write-Host "Next: set the GitHub variables listed in docs/DEPLOYMENT.md (ACR_NAME, RG_DEV, RG_PROD, APP_PREFIX_DEV, APP_PREFIX_PROD, AZURE_*)."
