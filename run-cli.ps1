param(
    [Parameter(ValueFromRemainingArguments = $true, Mandatory = $true)]
    [string[]]$ArgsForApp
)

$ErrorActionPreference = "Stop"

$project = Join-Path $PSScriptRoot "MksCanControl\MksCanControl.csproj"

if (-not (Test-Path $project)) {
    throw "Project file not found: $project"
}

dotnet run --project $project -- @ArgsForApp
