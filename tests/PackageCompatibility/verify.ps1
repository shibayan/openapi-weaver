#Requires -Version 7.4
param(
    [int[]] $SdkMajor = @([int](dotnet --version).Split('.')[0])
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$work = [System.IO.Directory]::CreateTempSubdirectory('OpenApiWeaver-')
try {
    $feed = Join-Path $work.FullName 'feed'
    $version = '0.0.0-local'
    dotnet pack "$PSScriptRoot/../../src/OpenApiWeaver/OpenApiWeaver.csproj" --configuration Release --no-restore --output $feed "-p:Version=$version"

    # Isolate the consumer from repository MSBuild imports, SDK selection and cached packages.
    foreach ($major in $SdkMajor) {
        $consumer = New-Item -ItemType Directory -Path (Join-Path $work.FullName "sdk-$major")
        Copy-Item -Path "$PSScriptRoot/PackageCompatibility.csproj", "$PSScriptRoot/Consumer.cs", "$PSScriptRoot/openapi.yaml" -Destination $consumer.FullName
        Push-Location $consumer.FullName
        try {
            @{ sdk = @{ version = "$major.0.100"; rollForward = 'latestFeature' } } | ConvertTo-Json | Set-Content global.json
            dotnet --version
            dotnet restore --source $feed --packages (Join-Path $consumer.FullName 'packages') "-p:OpenApiWeaverVersion=$version"
            dotnet build --configuration Release --no-restore -warnaserror "-p:OpenApiWeaverVersion=$version"
        }
        finally {
            Pop-Location
        }
    }
}
finally {
    $tempRoot = [System.IO.Path]::TrimEndingDirectorySeparator([System.IO.Path]::GetTempPath())
    if ($work.Parent.FullName -eq $tempRoot -and $work.Name.StartsWith('OpenApiWeaver-')) {
        Remove-Item -LiteralPath $work.FullName -Recurse -Force
    }
}
