param (
    [Parameter(Mandatory=$false)]
    [string]$Target = "BuildTestAndPackage"
)

$ErrorActionPreference = "Stop"

& dotnet tool restore

& dotnet cake build.cake --target $Target
