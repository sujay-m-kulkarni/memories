<#
.SYNOPSIS
  Builds a signed release APK on this laptop, the same as the pipeline's, into app\apk\.

.DESCRIPTION
  Asks for the signing key's password, keeps it only in this PowerShell process while the build runs,
  then clears it. The key itself is made once: docs/guides/build-pipeline.md, "One-time setup".

  Usually the pipeline makes releases (merge to main). Use this when GitHub is not an option.
  Every build signed with this key installs over the last one and keeps the phone paired. Run from the app folder:

    .\scripts\release-apk.ps1 -Keystore C:\Users\kulka\keys\memories.jks
    .\scripts\release-apk.ps1 -Keystore C:\Users\kulka\keys\memories.jks -Version 0.2.0
#>
param(
  [Parameter(Mandatory = $true)][string]$Keystore,
  [string]$Alias = 'memories',
  [ValidatePattern('^(\d+\.\d+\.\d+)?$')][string]$Version = ''
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Keystore)) { throw "Keystore not found: $Keystore" }

$secure = Read-Host 'Keystore password' -AsSecureString
$bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
$password = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
[Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)

$names = 'MEM_KEYSTORE_FILE', 'MEM_KEYSTORE_PASSWORD', 'MEM_KEY_ALIAS', 'MEM_KEY_PASSWORD', 'MEM_VERSION'
try {
  $env:MEM_KEYSTORE_FILE = (Resolve-Path $Keystore).Path
  $env:MEM_KEYSTORE_PASSWORD = $password
  $env:MEM_KEY_ALIAS = $Alias
  # The key password is the keystore password unless one was chosen separately when making the key.
  $env:MEM_KEY_PASSWORD = $password
  if ($Version) { $env:MEM_VERSION = $Version }
  npm run android:apk:release
  if ($LASTEXITCODE -ne 0) { throw 'The release build failed; see the output above.' }
}
finally {
  foreach ($name in $names) { Remove-Item "Env:$name" -ErrorAction SilentlyContinue }
  $password = $null
}
