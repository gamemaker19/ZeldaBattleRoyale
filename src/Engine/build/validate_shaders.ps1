# Checks every shader in assets/shaders against the GLSL spec with Khronos' reference compiler (glslang, bundled in the glslang folder).
# Drivers vary in strictness (NVIDIA's accepts code that Intel, AMD, Apple and Mesa reject), so passing here catches most compile errors
# players would otherwise hit on hardware we never test on. Throws if any shader fails. Run on its own or as part of build.ps1
$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path "$PSScriptRoot\..\..\..").Path
$glslang = "$PSScriptRoot\glslang\glslang.exe"
$shaders = @(Get-ChildItem "$repoRoot\assets\shaders" -Filter *.frag)

$failed = @()
foreach ($shader in $shaders) {
    # -d validates as #version 110 (desktop GLSL), which is what the shaders get without a #version line
    $output = & $glslang -d -S frag $shader.FullName
    if ($LASTEXITCODE -ne 0) {
        $failed += $shader.Name
        Write-Output $output
    }
}

if ($failed.Count -gt 0) {
    throw "Shader validation failed: $($failed -join ', ')"
}
Write-Output "Validated $($shaders.Count) shaders"
