param (
    [Parameter(Mandatory=$false)]
    [string]$Target = ""
)

$ErrorActionPreference = "Stop"

& dotnet tool restore

if($Target -eq "") {
    & dotnet cake build.cake --target "BuildTestAndPackage"
} else {
    & dotnet cake build.cake --target $Target
}
