param([switch]$RenderDetails, [switch]$VisualStudy, [switch]$SkipRegistryChecks, [switch]$GeneratedOnly, [switch]$InspectGenerated, [switch]$CorgiOnly, [switch]$FrameOnly, [switch]$CompileInteraction,
    [switch]$WindowPerformance, [string]$PerformanceAssembly, [string]$PerformanceOutput, [switch]$CadenceOnly, [switch]$CompanionOnly)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compilerPath)) { throw '.NET Framework 4.x compiler was not found.' }
$frameworkPath = Split-Path -Parent $compilerPath
$commonArgs = @('/nologo', '/optimize+', '/codepage:65001', "/resource:$projectRoot\assets\westie-home.ico,WestiePet.HomeIcon")
$commonArgs += "/resource:$projectRoot\assets\corgi-animation.frames,WestiePet.CorgiAnimation"
$commonArgs += "/resource:$projectRoot\assets\westie-generated.mesh,WestiePet.GeneratedMesh"
$commonArgs += "/resource:$projectRoot\assets\westie-generated.png,WestiePet.GeneratedTexture"
$commonArgs += "/resource:$projectRoot\assets\companion-westie.png,WestiePet.CompanionWestie"
$commonArgs += "/resource:$projectRoot\assets\companion-corgi.png,WestiePet.CompanionCorgi"
foreach ($name in @('System.dll','System.Core.dll','System.Xml.dll','System.Xml.Linq.dll','System.Drawing.dll','System.Windows.Forms.dll')) {
    $commonArgs += "/reference:$frameworkPath\$name"
}
foreach ($name in @('PresentationCore.dll','PresentationFramework.dll','WindowsBase.dll','System.Xaml.dll')) {
    $assemblyPath = Join-Path $frameworkPath "WPF\$name"
    if (-not (Test-Path -LiteralPath $assemblyPath)) { $assemblyPath = Join-Path $frameworkPath $name }
    $commonArgs += "/reference:$assemblyPath"
}
$sources = @("$projectRoot\Program.cs", "$projectRoot\PetWindow.cs", "$projectRoot\WestieModel.cs", "$projectRoot\GeneratedWestie.cs", "$projectRoot\SculptedCoat.cs", "$projectRoot\CorgiSprite.cs", "$projectRoot\CorgiFrames.cs")
function Test-AnimationCadence {
    $cadencePath = Join-Path $PSScriptRoot 'AnimationCadenceChecks.exe'
    & $compilerPath ($commonArgs + @('/target:exe','/main:AnimationCadenceChecks',"/out:$cadencePath") + $sources + @("$PSScriptRoot\AnimationCadenceChecks.cs"))
    if ($LASTEXITCODE -ne 0) { throw 'Animation cadence checks did not compile.' }
    & $cadencePath
    if ($LASTEXITCODE -ne 0) { throw 'Animation cadence or home-move checks failed.' }
}
if ($CadenceOnly) { Test-AnimationCadence; return }
if ($WindowPerformance) {
    $windowCheck = Join-Path $PSScriptRoot 'WindowPerformanceChecks.exe'
    $windowRefs = $commonArgs | Where-Object { $_ -like '/reference:*' }
    & $compilerPath (@('/nologo','/optimize+','/target:exe',"/out:$windowCheck") + $windowRefs + @("$PSScriptRoot\WindowPerformanceChecks.cs"))
    if ($LASTEXITCODE -ne 0) { throw 'Window performance diagnostic did not compile.' }
    if (-not $PerformanceAssembly) { $PerformanceAssembly = Join-Path $projectRoot '小白-西高地桌面宠物.exe' }
    if (-not $PerformanceOutput) { $PerformanceOutput = Join-Path $PSScriptRoot 'window-performance' }
    & $windowCheck $PerformanceAssembly $PerformanceOutput
    if ($LASTEXITCODE -ne 0) { throw 'Window performance diagnostic failed.' }
    return
}
if ($CompileInteraction) {
    $interactionPath = Join-Path $PSScriptRoot 'InteractionHarness.exe'
    & $compilerPath ($commonArgs + @('/target:winexe','/main:InteractionHarness',"/out:$interactionPath") + $sources + @("$PSScriptRoot\InteractionHarness.cs"))
    if ($LASTEXITCODE -ne 0) { throw 'Interaction harness did not compile.' }
    return
}
if ($FrameOnly) {
    $framePath = Join-Path $PSScriptRoot 'GeneratedFrameChecks.exe'
    & $compilerPath ($commonArgs + @('/target:exe','/main:GeneratedFrameChecks',"/out:$framePath") + $sources + @("$PSScriptRoot\GeneratedFrameChecks.cs"))
    if ($LASTEXITCODE -ne 0) { throw 'Generated frame checks did not compile.' }
    & $framePath
    if ($LASTEXITCODE -ne 0) { throw 'Generated frame checks failed.' }
    return
}
if ($CorgiOnly -or $CompanionOnly) {
    $checks = if ($CompanionOnly) { @('SettingsChecks','ArtworkUiChecks') } else { @('CorgiAnimationChecks','BreedChecks','ArtworkUiChecks') }
    foreach ($entry in $checks) {
        $checkPath = Join-Path $PSScriptRoot "$entry.exe"
        & $compilerPath ($commonArgs + @('/target:exe',"/main:$entry","/out:$checkPath") + $sources + @("$PSScriptRoot\$entry.cs"))
        if ($LASTEXITCODE -ne 0) { throw "$entry did not compile." }
        & $checkPath
        if ($LASTEXITCODE -ne 0) { throw "$entry failed." }
    }
    Write-Output ('All requested checks passed: ' + ($checks -join ', '))
    return
}
if ($GeneratedOnly) {
    $generatedPath = Join-Path $PSScriptRoot 'GeneratedChecks.exe'
    & $compilerPath ($commonArgs + @('/target:exe','/main:GeneratedChecks',"/out:$generatedPath") + $sources + @("$PSScriptRoot\GeneratedChecks.cs"))
    if ($LASTEXITCODE -ne 0) { throw 'Generated checks did not compile.' }
    if ($InspectGenerated) { & $generatedPath --inspect } else { & $generatedPath }
    if ($LASTEXITCODE -ne 0) { throw 'Generated checks failed.' }
    $framePath = Join-Path $PSScriptRoot 'GeneratedFrameChecks.exe'
    & $compilerPath ($commonArgs + @('/target:exe','/main:GeneratedFrameChecks',"/out:$framePath") + $sources + @("$PSScriptRoot\GeneratedFrameChecks.cs"))
    if ($LASTEXITCODE -ne 0) { throw 'Generated frame checks did not compile.' }
    & $framePath
    if ($LASTEXITCODE -ne 0) { throw 'Generated frame checks failed.' }
    return
}
$inputPath = Join-Path $PSScriptRoot 'InputChecks.exe'
Write-Output 'Checking shared pointer gestures with the archived procedural silhouette; shipping silhouette is checked by GeneratedChecks.'
& $compilerPath ($commonArgs + @('/define:LEGACY_WESTIE_QA','/target:exe','/main:InputChecks',"/out:$inputPath") + $sources + @("$PSScriptRoot\InputChecks.cs"))
if ($LASTEXITCODE -ne 0) { throw 'Pointer input checks did not compile.' }
& $inputPath
if ($LASTEXITCODE -ne 0) { throw 'Pointer input checks failed.' }
$settingsPath = Join-Path $PSScriptRoot 'SettingsChecks.exe'
& $compilerPath ($commonArgs + @('/target:exe','/main:SettingsChecks',"/out:$settingsPath") + $sources + @("$PSScriptRoot\SettingsChecks.cs"))
if ($LASTEXITCODE -ne 0) { throw 'Settings checks did not compile.' }
& $settingsPath
if ($LASTEXITCODE -ne 0) { throw 'Settings checks failed.' }
$exitCodePath = Join-Path $PSScriptRoot 'ExitCodeChecks.exe'
$exitCodeReferences = $commonArgs | Where-Object { $_ -like '/reference:*' }
& $compilerPath (@('/nologo','/optimize+','/codepage:65001','/target:exe','/main:ExitCodeChecks',"/out:$exitCodePath") + $exitCodeReferences + @("$projectRoot\Program.cs", "$PSScriptRoot\ExitCodeChecks.cs"))
if ($LASTEXITCODE -ne 0) { throw 'Entry-point exit-code checks did not compile.' }
foreach ($scenario in @('normal', 'error', 'failed-check')) {
    & $exitCodePath $scenario
    if ($LASTEXITCODE -ne 0) { throw "Entry-point exit-code check failed: $scenario" }
}
if ($SkipRegistryChecks) { Write-Output 'SKIP: isolated registry startup checks explicitly skipped in this restricted environment.' }
else {
$startupPath = Join-Path $PSScriptRoot 'StartupChecks.exe'
& $compilerPath ($commonArgs + @('/target:exe','/main:StartupChecks',"/out:$startupPath") + $sources + @("$PSScriptRoot\StartupChecks.cs"))
if ($LASTEXITCODE -ne 0) { throw 'Startup checks did not compile.' }
& $startupPath
if ($LASTEXITCODE -ne 0) { throw 'Startup checks failed.' }
}
$motionPath = Join-Path $PSScriptRoot 'MotionChecks.exe'
# These two historical checks deliberately instantiate the archived sculpted
# appearance. GeneratedChecks below verifies the actual shipping Westie.
Write-Output 'Checking archived procedural Westie motion and eye research.'
& $compilerPath ($commonArgs + @('/define:LEGACY_WESTIE_QA','/target:exe','/main:MotionChecks',"/out:$motionPath") + $sources + @("$PSScriptRoot\MotionChecks.cs"))
if ($LASTEXITCODE -ne 0) { throw 'Motion checks did not compile.' }
& $motionPath
if ($LASTEXITCODE -ne 0) { throw 'Motion checks failed.' }
$eyePath = Join-Path $PSScriptRoot 'EyeChecks.exe'
& $compilerPath ($commonArgs + @('/define:LEGACY_WESTIE_QA','/target:exe','/main:EyeChecks',"/out:$eyePath") + $sources + @("$PSScriptRoot\EyeChecks.cs"))
if ($LASTEXITCODE -ne 0) { throw 'Eye checks did not compile.' }
& $eyePath
if ($LASTEXITCODE -ne 0) { throw 'Eye visibility and proportion checks failed.' }
$generatedPath = Join-Path $PSScriptRoot 'GeneratedChecks.exe'
Write-Output 'Checking the shipping generated Westie mesh, eyes, interactions and input silhouette.'
& $compilerPath ($commonArgs + @('/target:exe','/main:GeneratedChecks',"/out:$generatedPath") + $sources + @("$PSScriptRoot\GeneratedChecks.cs"))
if ($LASTEXITCODE -ne 0) { throw 'Generated Westie checks did not compile.' }
& $generatedPath
if ($LASTEXITCODE -ne 0) { throw 'Generated Westie rendering and interaction checks failed.' }
$framePath = Join-Path $PSScriptRoot 'GeneratedFrameChecks.exe'
& $compilerPath ($commonArgs + @('/target:exe','/main:GeneratedFrameChecks',"/out:$framePath") + $sources + @("$PSScriptRoot\GeneratedFrameChecks.cs"))
if ($LASTEXITCODE -ne 0) { throw 'Generated frame checks did not compile.' }
& $framePath
if ($LASTEXITCODE -ne 0) { throw 'Generated frame checks failed.' }
$breedPath = Join-Path $PSScriptRoot 'BreedChecks.exe'
Test-AnimationCadence
$corgiPath = Join-Path $PSScriptRoot 'CorgiAnimationChecks.exe'
& $compilerPath ($commonArgs + @('/target:exe','/main:CorgiAnimationChecks',"/out:$corgiPath") + $sources + @("$PSScriptRoot\CorgiAnimationChecks.cs"))
if ($LASTEXITCODE -ne 0) { throw 'Corgi animation checks did not compile.' }
& $corgiPath
if ($LASTEXITCODE -ne 0) { throw 'Corgi frame playback or transparent input checks failed.' }
& $compilerPath ($commonArgs + @('/target:exe','/main:BreedChecks',"/out:$breedPath") + $sources + @("$PSScriptRoot\BreedChecks.cs"))
if ($LASTEXITCODE -ne 0) { throw 'Breed checks did not compile.' }
& $breedPath
if ($LASTEXITCODE -ne 0) { throw 'Breed rendering, switching or persistence checks failed.' }
$artworkUiPath = Join-Path $PSScriptRoot 'ArtworkUiChecks.exe'
& $compilerPath ($commonArgs + @('/target:exe','/main:ArtworkUiChecks',"/out:$artworkUiPath") + $sources + @("$PSScriptRoot\ArtworkUiChecks.cs"))
if ($LASTEXITCODE -ne 0) { throw 'Artwork UI checks did not compile.' }
& $artworkUiPath
if ($LASTEXITCODE -ne 0) { throw 'Artwork UI checks failed.' }
$validationPath = Join-Path $PSScriptRoot 'WestiePet.Validation.exe'
& $compilerPath ($commonArgs + @('/target:winexe','/main:WestiePet.Program',"/out:$validationPath", "/win32manifest:$projectRoot\app.manifest") + $sources)
if ($LASTEXITCODE -ne 0) { throw 'Application validation did not compile.' }
& (Join-Path $PSScriptRoot 'InvokeSelfTest.ps1') -Executable $validationPath
if ($RenderDetails) {
    Write-Output 'Rendering archived procedural Westie details; generated model views are in qa/generated.'
    $renderPath = Join-Path $PSScriptRoot 'RenderDetails.exe'
    & $compilerPath ($commonArgs + @('/define:LEGACY_WESTIE_QA','/target:exe','/main:RenderDetails',"/out:$renderPath") + $sources + @("$PSScriptRoot\RenderDetails.cs"))
    if ($LASTEXITCODE -ne 0) { throw 'Model renderer did not compile.' }
    & $renderPath --quick
    if ($LASTEXITCODE -ne 0) { throw 'Model render checks failed.' }
}
if ($VisualStudy) {
    Write-Output 'Rendering archived procedural appearance research; shipping Westie views are in qa/generated.'
    $studyPath = Join-Path $PSScriptRoot 'VisualStudy.exe'
    & $compilerPath ($commonArgs + @('/define:LEGACY_WESTIE_QA','/target:exe','/main:VisualStudy',"/out:$studyPath") + $sources + @("$PSScriptRoot\VisualStudy.cs"))
    if ($LASTEXITCODE -ne 0) { throw 'Visual study renderer did not compile.' }
    & $studyPath
    if ($LASTEXITCODE -ne 0) { throw 'Visual study render checks failed.' }
}
if ($SkipRegistryChecks) { Write-Output 'All requested non-registry checks passed; isolated startup registry checks were skipped.' }
else { Write-Output 'All checks passed.' }
