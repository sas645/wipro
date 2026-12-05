<#
  Protects main on GitHub: changes arrive only through a pull request that has
  one approving review and a green "Build and test" check. Run as the repo owner:

    gh auth login
    ./scripts/branch-protection.ps1 -Repo sas645/wipro
#>
param([string] $Repo = 'sas645/wipro')
$ErrorActionPreference = 'Stop'

# JSON goes through a file: Windows PowerShell 5.1 does not pipe text to native programs reliably.
function Invoke-GitHub([string] $method, [string] $path, $body) {
    $file = New-TemporaryFile
    try {
        [IO.File]::WriteAllText($file.FullName, ($body | ConvertTo-Json -Depth 6 -Compress), (New-Object Text.UTF8Encoding($false)))
        gh api -X $method $path --input $file.FullName | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "GitHub API call failed: $method $path" }
    }
    finally { Remove-Item $file.FullName -ErrorAction SilentlyContinue }
}

Invoke-GitHub PUT "repos/$Repo/branches/main/protection" @{
    required_status_checks           = @{ strict = $true; contexts = @('Build and test') }
    enforce_admins                   = $false
    required_pull_request_reviews    = @{ required_approving_review_count = 1; dismiss_stale_reviews = $true; require_code_owner_reviews = $true }
    restrictions                     = $null
    allow_force_pushes               = $false
    allow_deletions                  = $false
    required_conversation_resolution = $true
}

# Environments used by the CD workflow. "prod" needs your approval before the deploy job runs.
Invoke-GitHub PUT "repos/$Repo/environments/dev" @{}
$me = [int](gh api user --jq .id)
Invoke-GitHub PUT "repos/$Repo/environments/prod" @{ reviewers = @(@{ type = 'User'; id = $me }) }

Write-Host "main is protected; 'prod' deployments now wait for your approval."
