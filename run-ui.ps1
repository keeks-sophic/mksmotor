param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$ExtraArgs
)

$ErrorActionPreference = "Stop"

$project = Join-Path $PSScriptRoot "MksCanControl\MksCanControl.csproj"

if (-not (Test-Path $project)) {
    throw "Project file not found: $project"
}

dotnet run --project $project -- ui @ExtraArgs
