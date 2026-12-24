param(
    [string]$Version = "3.0.0",
    [string]$WebImageTar = "",
    [switch]$SkipWeb,
    [switch]$SkipPublish
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $root "artifacts"
$payload = Join-Path $artifacts "payload"
$installer = Join-Path $root "installer\HomeBuh.Setup"
$wxsPath = Join-Path $installer "Payload.wxs"

if (-not $SkipPublish) {
    if (Test-Path $payload) { Remove-Item -Recurse -Force $payload }
    New-Item -ItemType Directory -Force -Path (Join-Path $payload "client"), (Join-Path $payload "server"), (Join-Path $payload "web") | Out-Null

    dotnet publish (Join-Path $root "src\HB.Client.Tree\HB.Client.Tree.csproj") -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=false -p:Version=$Version -o (Join-Path $payload "client")
    if ($LASTEXITCODE -ne 0) { throw "Client publish failed" }

    dotnet publish (Join-Path $root "src\HB.Server\HB.Server.csproj") -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=false -p:Version=$Version -o (Join-Path $payload "server")
    if ($LASTEXITCODE -ne 0) { throw "Server publish failed" }

    dotnet publish (Join-Path $root "src\HB.Setup\HB.Setup.csproj") -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=false -p:Version=$Version -o (Join-Path $payload "server\tools")
    if ($LASTEXITCODE -ne 0) { throw "Setup publish failed" }

    $webTarPath = Join-Path $payload "web\homebuh-web-3.0.tar"
    if ($WebImageTar) {
        if (-not (Test-Path -LiteralPath $WebImageTar)) { throw "Web image tar not found: $WebImageTar" }
        Copy-Item -LiteralPath $WebImageTar -Destination $webTarPath -Force
    }
    elseif (-not $SkipWeb) {
        docker build -t hb-web:3.0 (Join-Path $root "src\HB.Web")
        if ($LASTEXITCODE -ne 0) { throw "Web docker build failed" }
        docker save -o $webTarPath hb-web:3.0
        if ($LASTEXITCODE -ne 0) { throw "Web docker save failed" }
    }
}

function Escape-Xml([string]$value) {
    return $value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace('"', "&quot;")
}

function New-Id([string]$prefix, [string]$relativePath) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $hash = ($sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($relativePath)) | ForEach-Object { $_.ToString("x2") }) -join ""
    return "$prefix" + $hash.Substring(0, 16)
}

function New-GuidFor([string]$relativePath) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $bytes = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes("component|" + $relativePath))
    $guidBytes = New-Object byte[] 16
    [Array]::Copy($bytes, $guidBytes, 16)
    $guidBytes[6] = ($guidBytes[6] -band 0x0F) -bor 0x50
    $guidBytes[8] = ($guidBytes[8] -band 0x3F) -bor 0x80
    return ([Guid]::new($guidBytes)).ToString("B").ToUpperInvariant()
}

function Add-DirectoryContent {
    param(
        [System.Text.StringBuilder]$builder,
        [string]$diskDirectory,
        [string]$relativeRoot,
        [string]$componentPrefix,
        [string]$relDir,
        [System.Collections.Generic.List[string]]$componentIds
    )

    if (-not (Test-Path $diskDirectory)) { return }

    $files = Get-ChildItem -Path $diskDirectory -File | Sort-Object Name
    foreach ($file in $files) {
        $relative = if ($relDir) { $relDir + "\" + $file.Name } else { $file.Name }
        $relKey = $relativeRoot + "\" + $relative
        $componentId = New-Id "cmp_" "$componentPrefix|$relKey"
        $fileId = New-Id "fil_" "$componentPrefix|$relKey"
        $componentGuid = New-GuidFor "$componentPrefix|$relKey"
        $extra = $null
        $fileChildren = $null
        if ($file.Name -ieq "HB.Client.Tree.exe" -and $relativeRoot -eq "client" -and -not $relDir) {
            $fileChildren = @"
          <Shortcut Id="ClientStartMenuShortcut"
                    Name="Домашняя бухгалтерия HB 3.0"
                    Description="Домашняя бухгалтерия HB 3.0"
                    Directory="APPLICATIONFOLDER"
                    Advertise="yes"
                    WorkingDirectory="CLIENTDIR" />
          <Shortcut Id="ClientDesktopShortcut"
                    Name="Домашняя бухгалтерия HB 3.0"
                    Description="Домашняя бухгалтерия HB 3.0"
                    Directory="DesktopFolder"
                    Advertise="yes"
                    WorkingDirectory="CLIENTDIR" />
"@
            $extra = @"
        <RemoveFolder Id="RemoveApplicationFolder" Directory="APPLICATIONFOLDER" On="uninstall" />
"@
        }
        if ($file.Name -ieq "HB.Setup.exe" -and $relativeRoot -eq "server\tools" -and -not $relDir) {
            $componentId = "SetupExeComponent"
            $fileId = "SetupExe"
        }
        if ($file.Name -ieq "HB.Server.exe" -and $relativeRoot -eq "server" -and -not $relDir) {
            $componentId = "ServerExeComponent"
            $fileId = "ServerExe"
            $extra = @"
        <ServiceInstall Id="HomeBuhServerService"
                        Name="HBSvc"
                        DisplayName="HB 3.0 Service"
                        Description="HB 3.0 HTTP API (LocalDB HomeBuhServer)"
                        Type="ownProcess"
                        Start="auto"
                        Account="NT AUTHORITY\NetworkService"
                        ErrorControl="normal"
                        Vital="yes" />
"@
        }
        $componentIds.Add($componentId)
        [void]$builder.AppendLine("      <Component Id=`"$componentId`" Guid=`"$componentGuid`">")
        if ($fileChildren) {
            [void]$builder.AppendLine("        <File Id=`"$fileId`" KeyPath=`"yes`" Source=`"`$(var.PayloadDir)\$relativeRoot\$relative`">")
            [void]$builder.AppendLine($fileChildren.TrimEnd())
            [void]$builder.AppendLine("        </File>")
        } else {
            [void]$builder.AppendLine("        <File Id=`"$fileId`" KeyPath=`"yes`" Source=`"`$(var.PayloadDir)\$relativeRoot\$relative`" />")
        }
        if ($extra) { [void]$builder.AppendLine($extra) }
        [void]$builder.AppendLine("      </Component>")
    }

    $directories = Get-ChildItem -Path $diskDirectory -Directory | Sort-Object Name
    foreach ($directory in $directories) {
        if ($relativeRoot -eq "server" -and -not $relDir -and $directory.Name -ieq "tools") {
            continue
        }

        $childRel = if ($relDir) { $relDir + "\" + $directory.Name } else { $directory.Name }
        $dirId = New-Id "dir_" "$componentPrefix|$childRel"
        [void]$builder.AppendLine("      <Directory Id=`"$dirId`" Name=`"$(Escape-Xml $directory.Name)`">")
        Add-DirectoryContent -builder $builder -diskDirectory $directory.FullName -relativeRoot $relativeRoot -componentPrefix $componentPrefix -relDir $childRel -componentIds $componentIds
        [void]$builder.AppendLine("      </Directory>")
    }
}

function Add-DirectoryFiles {
    param(
        [System.Text.StringBuilder]$builder,
        [string]$groupDirectoryId,
        [string]$diskDirectory,
        [string]$relativeRoot,
        [string]$componentPrefix,
        [System.Collections.Generic.List[string]]$componentIds
    )

    if (-not (Test-Path $diskDirectory)) { return }

    [void]$builder.AppendLine("    <DirectoryRef Id=`"$groupDirectoryId`">")
    Add-DirectoryContent -builder $builder -diskDirectory $diskDirectory -relativeRoot $relativeRoot -componentPrefix $componentPrefix -relDir "" -componentIds $componentIds
    [void]$builder.AppendLine("    </DirectoryRef>")
}

$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('<?xml version="1.0" encoding="utf-8"?>')
[void]$sb.AppendLine('<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs">')
[void]$sb.AppendLine('  <Fragment>')

$groups = @(
    @{ Id = "ClientComponents"; Dir = "CLIENTDIR"; Prefix = "client"; Path = "client"; Root = "client" },
    @{ Id = "ServerComponents"; Dir = "SERVERDIR"; Prefix = "server"; Path = "server"; Root = "server" },
    @{ Id = "WebComponents"; Dir = "WEBDIR"; Prefix = "web"; Path = "web"; Root = "web" }
)

$groups | ForEach-Object {
    $script:ids = New-Object System.Collections.Generic.List[string]
    Add-DirectoryFiles -builder $sb -groupDirectoryId $_.Dir -diskDirectory (Join-Path $payload $_.Path) -relativeRoot $_.Root -componentPrefix $_.Prefix -componentIds $script:ids
    [void]$sb.AppendLine("    <ComponentGroup Id=`"$($_.Id)`">")
    foreach ($id in $script:ids) { [void]$sb.AppendLine("      <ComponentRef Id=`"$id`" />") }
    [void]$sb.AppendLine("    </ComponentGroup>")
}

$toolsIds = New-Object System.Collections.Generic.List[string]
Add-DirectoryFiles -builder $sb -groupDirectoryId "TOOLSDIR" -diskDirectory (Join-Path $payload "server\tools") -relativeRoot "server\tools" -componentPrefix "tools" -componentIds $toolsIds
[void]$sb.AppendLine('    <ComponentGroup Id="ToolsComponents">')
foreach ($id in $toolsIds) { [void]$sb.AppendLine("      <ComponentRef Id=`"$id`" />") }
[void]$sb.AppendLine('    </ComponentGroup>')

[void]$sb.AppendLine('  </Fragment>')
[void]$sb.AppendLine('</Wix>')
[System.IO.File]::WriteAllText($wxsPath, $sb.ToString(), (New-Object System.Text.UTF8Encoding($false)))

if (Test-Path (Join-Path $payload "web\homebuh-web-3.0.tar")) {
    # nothing extra: tar is included by the web component group
}

dotnet build $installer\HomeBuh.Setup.wixproj -c Release -p:ProductVersion=$Version -p:PayloadDir=$payload
if ($LASTEXITCODE -ne 0) { throw "WiX build failed" }

$msi = Get-ChildItem -Path (Join-Path $installer "bin") -Filter "*.msi" -Recurse | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($msi) {
    New-Item -ItemType Directory -Force -Path $artifacts | Out-Null
    Copy-Item $msi.FullName (Join-Path $artifacts $msi.Name) -Force
    Write-Host "MSI: $(Join-Path $artifacts $msi.Name)"
}
