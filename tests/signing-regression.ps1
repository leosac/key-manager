param()
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot -Parent
Set-Location $repo
$run = Join-Path $repo ("artifacts\signing-regression\" + [guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $run) { throw "Refusing to reuse staging directory: $run" }
New-Item -ItemType Directory -Path $run | Out-Null
Write-Host "Regression artifacts (retained): $run"
$publishRoot = Join-Path $run 'staging\publish'
$publish = Join-Path $publishRoot 'key-manager\portable'
$debugPublish = Join-Path $run 'debug-publish'
$output = Join-Path $run 'staging\installers\key-manager'
$config = Get-Content '.github\workflow-config.json' -Raw | ConvertFrom-Json
$required = @($config.installers | Where-Object name -eq 'key-manager' | ForEach-Object { $_.'signed-files' })
if ($required.Count -eq 0) { throw 'The signed input list is empty.' }
function Run-Dotnet([string[]] $Arguments) {
    Write-Host ('dotnet ' + ($Arguments -join ' '))
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $LASTEXITCODE" }
}
function Assert-File([string] $Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Missing file: $Path" }
}
Run-Dotnet @('publish', 'KeyManager\KeyManager.csproj', '-c', 'Release', '-o', $publish, '-v:quiet', '-clp:ErrorsOnly')
Run-Dotnet @('publish', 'KeyManager\KeyManager.csproj', '-c', 'Debug', '-o', $debugPublish, '-v:quiet', '-clp:ErrorsOnly')
foreach ($path in $required) { Assert-File (Join-Path $publishRoot $path) }
$pluginDependencies = @{
    HSM_PKCS11 = @('Pkcs11Interop.dll'); LCP = @('CredentialProvisioning.API.dll', 'Refit.dll');
    NXP_SAM = @('LibLogicalAccessNetCE.dll'); CNG = @('Vanara.Core.dll');
    KeePass = @('KeePassLib.dll'); SAM_SE = @('LibFT260.dll', 'SPSE_DLL.dll')
}
foreach ($plugin in $pluginDependencies.Keys) {
    foreach ($dependency in $pluginDependencies[$plugin]) { Assert-File (Join-Path $publish "Plugins\$plugin\$dependency") }
}
$nativeRoot = 'KeyManager.Library.KeyStore.SAM_SE\DLL'
$debugNative = Join-Path $nativeRoot 'Debug'
if (-not (Test-Path -LiteralPath $debugNative -PathType Container)) { $debugNative = Join-Path $nativeRoot 'Release' }
foreach ($file in @('LibFT260.dll', 'SPSE_DLL.dll')) {
    $expectedHash = (Get-FileHash (Join-Path $debugNative $file)).Hash
    $actualHash = (Get-FileHash (Join-Path $debugPublish "Plugins\SAM_SE\$file")).Hash
    if ($expectedHash -ne $actualHash) { throw "Debug publish selected the wrong native $file" }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Get-WixFileSources([string] $Database) {
    $archive = [System.IO.Compression.ZipFile]::OpenRead($Database)
    try {
        $reader = [System.IO.StreamReader]::new($archive.GetEntry('wix-ir.json').Open())
        try { $ir = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
    } finally { $archive.Dispose() }
    foreach ($section in $ir.sections) {
        foreach ($symbol in $section.symbols) {
            if ($symbol.type -ne 'File') { continue }
            foreach ($field in $symbol.fields) {
                if ($null -ne $field -and $null -ne $field.data -and $null -ne $field.data.PSObject.Properties['path']) {
                    [System.IO.Path]::GetFullPath([string] $field.data.path)
                }
            }
        }
    }
}
function Check-Installers([string] $Name, [string[]] $Cultures, [bool] $Signed) {
    foreach ($culture in $Cultures) {
        $msi = Join-Path $output "$culture\$Name.msi"
        $pdb = Join-Path $output "$culture\$Name.wixpdb"
        Assert-File $msi; Assert-File $pdb
        $sources = @(Get-WixFileSources $pdb)
        $ours = @($sources | Where-Object { [System.IO.Path]::GetFileName($_) -like 'KeyManager*.dll' -or [System.IO.Path]::GetFileName($_) -eq 'KeyManager.exe' })
        if ($ours.Count -ne $required.Count) { throw "Unexpected number of KeyManager sources in $pdb`: $($ours.Count)" }
        $actualNames = @($ours | ForEach-Object { [System.IO.Path]::GetFileName($_) } | Sort-Object)
        $expectedNames = @($required | ForEach-Object { [System.IO.Path]::GetFileName($_) } | Sort-Object)
        if (Compare-Object $actualNames $expectedNames) { throw "Unexpected KeyManager inputs in $pdb" }
        if ($Signed) {
            foreach ($relative in $required) {
                $path = [System.IO.Path]::GetFullPath((Join-Path $publishRoot $relative))
                if ($sources -notcontains $path) { throw "Missing signed input in $pdb`: $path" }
            }
        } else {
            foreach ($source in $ours) {
                if ($source.StartsWith($publishRoot, [System.StringComparison]::OrdinalIgnoreCase)) { throw "Unsigned build used staging input: $source" }
            }
        }
    }
}
function Build-Wix([string] $Name, [string] $Version, [bool] $Signed, [string] $Culture, [bool] $Ide) {
    $arguments = @('msbuild', 'KeyManager.Setup\KeyManager.Setup.wixproj', '-t:Build', '-p:Configuration=Release', '-p:Platform=x64', "-p:OutputPath=$output", "-p:OutputName=$Name", "-p:Version=$Version", '-v:quiet', '-clp:ErrorsOnly')
    if ($Signed) { $arguments += "-p:SignedBinariesPath=$publishRoot" }
    if ($Culture) { $arguments += "-p:Cultures=$Culture" }
    if ($Ide) { $arguments += @('-p:BuildingInsideVisualStudio=true', '-p:BuildProjectReferences=false') }
    Run-Dotnet $arguments
    $expectedCultures = @(if ($Culture) { $Culture } else { 'en-US'; 'fr-FR' })
    Check-Installers $Name $expectedCultures $Signed
}
Build-Wix 'KeyManager.Setup-1.29.1' '1.29.1' $false '' $false
Build-Wix 'KeyManager.Setup-1.29.1' '1.29.1' $true '' $false
Build-Wix 'KeyManager.Setup-1.29.1' '1.29.1' $true '' $false
Build-Wix 'KeyManager.Setup-1.29.2' '1.29.2' $false '' $false
Build-Wix 'KeyManager.Setup-1.29.2' '1.29.2' $false 'en-US' $false
Build-Wix 'KeyManager.Setup-1.29.2' '1.29.2' $true '' $true
Write-Host "PASS. Unsigned binaries for signing: $publishRoot"
Write-Host "PASS. Installer outputs: $output"
Write-Host 'No Authenticode signatures were created; signed-input tests use unsigned staged files.'
