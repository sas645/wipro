<#
  Talks to the CourierTrack MCP server the way an agent does (JSON-RPC over Streamable HTTP):
  initialize -> tools/list -> list_my_shipments -> track_parcel -> reschedule_delivery.

    ./scripts/mcp-smoke.ps1                       # local: gateway :5000, MCP :5200
    ./scripts/mcp-smoke.ps1 -Mcp https://<host>/mcp -Gateway https://<gateway>
#>
param(
    [string] $Mcp = 'http://localhost:5200/mcp',
    [string] $Gateway = 'http://localhost:5000',
    [string] $Email = 'customer@couriertrack.dev',
    [string] $Password = 'Courier@123'   # seeded demo account, see DbSeeder
)
$ErrorActionPreference = 'Stop'
$script:id = 0

$token = (Invoke-RestMethod "$Gateway/auth/token" -Method Post -ContentType 'application/json' `
    -Body (@{ email = $Email; password = $Password } | ConvertTo-Json)).accessToken
Write-Host "Signed in as $Email" -ForegroundColor DarkGray

function Invoke-Mcp([string] $method, $params = @{}) {
    $script:id++
    $body = @{ jsonrpc = '2.0'; id = $script:id; method = $method; params = $params } | ConvertTo-Json -Depth 10 -Compress
    $res = Invoke-WebRequest $Mcp -Method Post -UseBasicParsing -ContentType 'application/json' -Body $body -Headers @{
        Accept = 'application/json, text/event-stream'; Authorization = "Bearer $token" }
    # Streamable HTTP may answer as plain JSON or as one SSE "data:" line.
    $json = ($res.Content -split "`n" | Where-Object { $_ -like 'data:*' } | Select-Object -Last 1)
    if ($json) { $json = $json.Substring(5) } else { $json = $res.Content }
    $msg = $json | ConvertFrom-Json
    if ($msg.error) { throw "MCP error: $($msg.error.message)" }
    $msg.result
}

function Invoke-Tool([string] $name, $arguments = @{}) {
    $r = Invoke-Mcp 'tools/call' @{ name = $name; arguments = $arguments }
    ($r.content | Where-Object type -eq 'text' | Select-Object -First 1).text | ConvertFrom-Json
}

$init = Invoke-Mcp 'initialize' @{ protocolVersion = '2025-06-18'; capabilities = @{}; clientInfo = @{ name = 'smoke'; version = '1' } }
Write-Host "Server: $($init.serverInfo.name) $($init.serverInfo.version)"

$tools = (Invoke-Mcp 'tools/list').tools
Write-Host "Tools:  $(($tools | ForEach-Object name) -join ', ')"

$mine = Invoke-Tool 'list_my_shipments'
Write-Host "list_my_shipments -> ok=$($mine.ok), $(@($mine.data).Count) shipments"
$target = @($mine.data) | Where-Object { $_.status -in 'DeliveryFailed', 'InTransit', 'AtHub', 'Rescheduled' } | Select-Object -First 1
if (-not $target) { throw 'No reschedulable shipment for this customer.' }

$track = Invoke-Tool 'track_parcel' @{ awb = $target.awbNumber }
Write-Host "track_parcel $($target.awbNumber) -> ok=$($track.ok), status=$($track.data.statusLabel)"

$bad = Invoke-Tool 'track_parcel' @{ awb = 'hello' }
Write-Host "track_parcel 'hello' -> ok=$($bad.ok), error=$($bad.error)"

$date = (Get-Date).AddDays(2).ToString('yyyy-MM-dd')
$re = Invoke-Tool 'reschedule_delivery' @{ awb = $target.awbNumber; date = $date; slot = 'Evening' }
Write-Host "reschedule_delivery $($target.awbNumber) $date Evening -> ok=$($re.ok), status=$($re.data.status) $($re.error)"

$late = Invoke-Tool 'reschedule_delivery' @{ awb = $target.awbNumber; date = (Get-Date).AddDays(30).ToString('yyyy-MM-dd'); slot = 'Morning' }
Write-Host "reschedule 30 days out -> ok=$($late.ok), error=$($late.error)"
