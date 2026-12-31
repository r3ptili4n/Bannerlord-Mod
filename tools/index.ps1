$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath("$PSScriptRoot\..")
$project = Join-Path $root 'src\AIBannerFix.csproj'
$paths = (dotnet msbuild $project -getProperty:GameFolder,McmDll,TargetFrameworkDirectory -target:GetReferenceAssemblyPaths -nologo | Out-String | ConvertFrom-Json).Properties
if ($LASTEXITCODE -ne 0) { throw 'Build the project first.' }
$net = $paths.TargetFrameworkDirectory.Split(';')[0].TrimEnd('\')
dotnet run --project "$PSScriptRoot\ApiIndex\ApiIndex.csproj" -- $root $paths.GameFolder $net $paths.McmDll
if ($LASTEXITCODE -ne 0) { throw 'Index generation failed.' }
