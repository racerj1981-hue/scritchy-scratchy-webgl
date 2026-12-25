param(
  [string]$ProjectPath = (Join-Path $PSScriptRoot "..\..\ScritchyScratchy_FullUnityProject"),
  [string]$UnityEditor = "C:\Users\JWT05\UnityEditors\6000.0.83f1\Editor",
  [string]$Dotnet = "C:\Program Files\dotnet\dotnet.exe"
)
$ErrorActionPreference = "Stop"
$ProjectPath = (Resolve-Path $ProjectPath).Path
$tools = $PSScriptRoot
$mb = Join-Path $UnityEditor "Data\MonoBleedingEdge"
$um = Join-Path $UnityEditor "Data\Managed\UnityEngine"
$scriptAsm = Join-Path $ProjectPath "Library\ScriptAssemblies"
$sdk = Get-ChildItem (Join-Path (Split-Path $Dotnet) "sdk") -Directory | Sort-Object Name -Descending | Select-Object -First 1
$csc = Join-Path $sdk.FullName "Roslyn\bincore\csc.dll"
$pristine = Join-Path $tools "ScritchyGame_before_patch.dll"
$helperDll = Join-Path $tools "ScritchyPatches.dll"
$patcher = Join-Path $tools "PatchGame.exe"

# 1. Compile the helper assembly against the pristine (unpatched) game assembly.
$cscArgs = @(
  $csc, "-nologo", "-target:library", "-nostdlib", "-out:$helperDll",
  "-r:$mb\lib\mono\4.5\mscorlib.dll",
  "-r:$mb\lib\mono\4.5\Facades\netstandard.dll",
  "-r:$pristine",
  "-r:$um\UnityEngine.CoreModule.dll",
  "-r:$um\UnityEngine.AudioModule.dll",
  "-r:$um\UnityEngine.UIModule.dll",
  "-r:$um\UnityEngine.Physics2DModule.dll",
  "-r:$scriptAsm\Unity.InputSystem.dll",
  "-r:$scriptAsm\Unity.TextMeshPro.dll",
  "-r:$scriptAsm\UnityEngine.UI.dll",
  (Join-Path $tools "ScritchyPatches.cs")
)
& $Dotnet @cscArgs
if ($LASTEXITCODE -ne 0) { throw "Failed to compile ScritchyPatches.cs" }

# 2. Compile the Cecil patcher.
& (Join-Path $mb "bin\mono.exe") (Join-Path $mb "lib\mono\4.5\mcs.exe") `
  "-r:$(Join-Path $tools 'Mono.Cecil.dll')" `
  "-r:$(Join-Path $mb 'lib\mono\4.5\Facades\netstandard.dll')" `
  "-out:$patcher" (Join-Path $tools "PatchGame.cs")
if ($LASTEXITCODE -ne 0) { throw "Failed to compile PatchGame.cs" }

# 3. Apply the patches to a fresh copy of the game assembly.
$plugins = Join-Path $ProjectPath "Assets\Plugins"
Copy-Item $pristine (Join-Path $plugins "ScritchyGame.dll") -Force
Copy-Item $helperDll (Join-Path $plugins "ScritchyPatches.dll") -Force
& (Join-Path $mb "bin\mono.exe") $patcher (Join-Path $plugins "ScritchyGame.dll") (Join-Path $plugins "ScritchyPatches.dll")
if ($LASTEXITCODE -ne 0) { throw "Patcher failed" }
Write-Host "Patched ScritchyGame.dll in $plugins"
