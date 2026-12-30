param([switch]$Check,[switch]$OnlyTests,[string]$OutDir=$PSScriptRoot)
$ErrorActionPreference='Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc=Join-Path $fx 'csc.exe'
if (!(Test-Path -LiteralPath $csc)) {throw 'Need .NET Framework 4.8 x64'}
if((Get-FileHash -LiteralPath "$PSScriptRoot\lib\YamlDotNet.dll").Hash -ne '9172F0758ED76963E0EDE3B5CA9A1FB5B82F64C7E7A92CB3A6DE39EFA933A668'){throw 'YamlDotNet 16.3.0 file mismatch'}
$refs=@('System','System.Core','System.Drawing','System.Windows.Forms','System.Web.Extensions','System.Xaml','System.Security','System.Xml','Microsoft.CSharp','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework')
$args0=@('/nologo','/langversion:5','/codepage:65001','/utf8output','/platform:x64','/optimize+','/warn:4',"/reference:$PSScriptRoot\lib\YamlDotNet.dll")
$gz=Join-Path $env:TEMP ('YamlDotNet-'+[Guid]::NewGuid().ToString('N')+'.dll.gz')
try {
    $src=[IO.File]::OpenRead("$PSScriptRoot\lib\YamlDotNet.dll")
    try {
        $dst=[IO.File]::Create($gz)
        try {
            $zip=[IO.Compression.GZipStream]::new($dst,[IO.Compression.CompressionLevel]::Optimal)
            try {$src.CopyTo($zip)} finally {$zip.Dispose()}
        } finally {$dst.Dispose()}
    } finally {$src.Dispose()}
    $args0+="/resource:$gz,YamlDotNet.dll.gz"
    $args0+=@($refs|ForEach-Object { '/reference:' + $fx + '\' + $_ + '.dll' })
    Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.xaml'|ForEach-Object {$args0+=('/resource:'+$_.FullName+','+$_.Name)}
    if(Test-Path "$PSScriptRoot\src\switch.ico"){$args0+=@("/win32icon:$PSScriptRoot\src\switch.ico","/resource:$PSScriptRoot\src\switch.ico,switch.ico")}
    if(Test-Path "$PSScriptRoot\src\app.manifest"){$args0+="/win32manifest:$PSScriptRoot\src\app.manifest"}
    $files=@(Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs' | ForEach-Object FullName)
    if(!$OnlyTests) {
        if(!(Test-Path -LiteralPath $OutDir)){[void](New-Item -Force -ItemType Directory -Path $OutDir)}
        $outExe=Join-Path $OutDir 'VPN-switch.exe'
        & $csc @args0 /target:winexe /main:SwitchDesk.Program "/out:$outExe" @files
        if($LASTEXITCODE){throw 'App compilation failed.'}
        Get-FileHash -LiteralPath $outExe|Format-List Hash,Path
    }
    if($Check -or $OnlyTests) {
        [void](New-Item -Force -ItemType Directory -Path "$PSScriptRoot\checks")
        $files+=@(Get-ChildItem -LiteralPath "$PSScriptRoot\tests" -Filter '*.cs' | ForEach-Object FullName)
        & $csc @args0 /target:exe /define:CHECKS /main:SwitchDesk.Tests "/out:$PSScriptRoot\checks\Tests.exe" @files
        if($LASTEXITCODE){throw 'Test compilation failed.'}
    }
} finally {
    if(Test-Path -LiteralPath $gz){Remove-Item -LiteralPath $gz -Force -ErrorAction SilentlyContinue}
}
