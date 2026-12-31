[CmdletBinding()]
param(
    [string]$GameFolder,
    [string]$ModuleRoot,
    [string]$McmDll
)
$ErrorActionPreference = 'Stop'
if (!$GameFolder) { $GameFolder = [IO.Path]::GetFullPath("$PSScriptRoot\..\..\..\..") }
if (!$ModuleRoot) { $ModuleRoot = [IO.Path]::GetFullPath("$PSScriptRoot\..") }
$gameBin = Join-Path $GameFolder 'bin\Win64_Shipping_Client'
if (!$McmDll) {
    $McmDll = Join-Path $GameFolder 'Modules\1.5.7\Bannerlord.MBOptionScreen\bin\Win64_Shipping_Client\MCMv5.dll'
    if (!(Test-Path -LiteralPath $McmDll)) {
        $McmDll = Join-Path $GameFolder 'Modules\Bannerlord.MBOptionScreen\bin\Win64_Shipping_Client\MCMv5.dll'
    }
}
function Assert-SbtCheck([bool]$Ok, [string]$Description) {
    if (!$Ok) { throw "Failed: $Description" }
    Write-Output "PASS $Description"
}
$game = [xml](Get-Content -Raw -LiteralPath "$gameBin\Version.xml" -Encoding UTF8)
Assert-SbtCheck ($game.Version.Singleplayer.Value -eq 'v1.5.7') 'Game v1.5.7'
$meta = ([xml](Get-Content -Raw -LiteralPath "$ModuleRoot\SubModule.xml" -Encoding UTF8)).Module
$entry = $meta.SubModules.SubModule
Assert-SbtCheck ($meta.Id.value -ceq 'SoldierBehaviorTweaks' -and $meta.Version.value -eq 'v1.5.7' -and $entry.DLLName.value -ceq 'SoldierBehaviorTweaks.dll') 'Module identity and version'
foreach ($dep in $meta.DependedModules.DependedModule) {
    $depPath = Join-Path $GameFolder ("Modules\" + $dep.Id + "\SubModule.xml")
    if ($dep.Id -eq 'Bannerlord.MBOptionScreen') { $depPath = Join-Path (Split-Path $McmDll) '..\..\SubModule.xml' }
    $depId = ([xml](Get-Content -Raw -LiteralPath $depPath -Encoding UTF8)).Module.Id.value
    Assert-SbtCheck ($depId -ceq $dep.Id) "Dependency $depId"
}
foreach ($name in 'TaleWorlds.Library','TaleWorlds.Core','TaleWorlds.MountAndBlade') {
    [void][Reflection.Assembly]::LoadFrom("$gameBin\$name.dll")
}
$mcm = [Reflection.Assembly]::LoadFrom($McmDll)
$dll = Join-Path $ModuleRoot ('bin\Win64_Shipping_Client\' + $entry.DLLName.value)
$asm = [Reflection.Assembly]::LoadFrom($dll)
Assert-SbtCheck ($asm.GetName().Name -ceq $meta.Id.value -and $asm.GetName().Version.ToString() -eq '1.5.7.0') 'Assembly v1.5.7.0'
Assert-SbtCheck ($asm.GetType($entry.SubModuleClassType.value,$true).IsSubclassOf([TaleWorlds.MountAndBlade.MBSubModuleBase])) 'Launcher entry class'
$refs = $asm.GetReferencedAssemblies()
$ref = $refs | Where-Object Name -eq 'MCMv5'
Assert-SbtCheck ($ref.FullName -eq $mcm.FullName) "MCM $($ref.Version)"
$tw = @($refs | Where-Object Name -like 'TaleWorlds.*')
foreach ($r in $tw) {
    $n = [Reflection.AssemblyName]::GetAssemblyName("$gameBin\$($r.Name).dll")
    if ($r.FullName -ne $n.FullName) { throw "Assembly mismatch: $r" }
}
Assert-SbtCheck ($tw.Count -gt 0) "$($tw.Count) TaleWorlds assembly references"
$behaviors = @($asm.GetTypes() | Where-Object { $_.IsSubclassOf([TaleWorlds.MountAndBlade.MissionBehavior]) })
Assert-SbtCheck ($behaviors.Count -eq 6) 'Six mission behaviors load'
foreach ($t in $behaviors) {
    $behavior = [Activator]::CreateInstance($t,$true)
    Assert-SbtCheck ($behavior.BehaviorType -eq [TaleWorlds.MountAndBlade.MissionBehaviorType]::Other) $t.Name
}
$settings = $asm.GetType('SoldierBehaviorTweaks.SoldierBehaviorTweaksSettings',$true)
$props = @($settings.GetProperties([Reflection.BindingFlags]'Public,Instance,DeclaredOnly') | Where-Object CanWrite)
Assert-SbtCheck ($props.Count -eq 15) 'MCM settings'
$defaults = [Activator]::CreateInstance($settings,$true)
Assert-SbtCheck ($defaults.EnableDiagnosticLogging -eq $false) 'Diagnostics off by default'
$logType = $asm.GetType('SoldierBehaviorTweaks.DiagnosticLog',$true)
$logDir = $logType.GetMethod('GetLogDirectory',[Reflection.BindingFlags]'NonPublic,Static').Invoke($null,$null)
$expectedDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'SoldierBehaviorTweaks\Logs'
Assert-SbtCheck ($logDir -eq $expectedDir) 'Diagnostic files outside the module'
$logType::StartMission($null,'verify')
Assert-SbtCheck ($logType::IsEnabled -eq $false -and $logType::FilePath -eq '') 'No log opened without MCM settings'
$bindings = [xml](Get-Content -Raw -LiteralPath "$ModuleRoot\GUI\Prefabs\FormationCrouchPopup.xml" -Encoding UTF8)
$type = [SoldierBehaviorTweaks.FormationCrouchPopupVM]
$properties = @($bindings.SelectNodes('//@*') | Where-Object {$_.Value.StartsWith('@')} | ForEach-Object {$_.Value.Substring(1)})
$commands = @($bindings.SelectNodes('//@Command.Click') | ForEach-Object Value)
foreach ($p in $properties) { if (!$type.GetProperty($p)) { throw "Unknown VM property $p" } }
foreach ($c in $commands) { if (!$type.GetMethod($c)) { throw "Unknown VM command $c" } }
Assert-SbtCheck ($properties.Count -eq 7 -and $commands.Count -eq 6) 'Prefab bindings'
$vm = [SoldierBehaviorTweaks.FormationCrouchPopupVM]::new(-1, [Func[int,bool]]{param($i) $i -eq 1})
$vm.ExecuteScrollLeft()
Assert-SbtCheck ($vm.SelectedFormationIndex -eq 0 -and $vm.IsCrouchUp) 'First formation'
$vm.ExecuteScrollRight()
Assert-SbtCheck ($vm.SelectedFormationIndex -eq 1 -and $vm.IsCrouchDown) 'Crouch state lookup'
$vm.ExecuteSetCrouchUp()
Assert-SbtCheck ($vm.IsCrouchUp) 'Stand'
$vm.ExecuteSetCrouchDown()
Assert-SbtCheck ($vm.IsCrouchDown) 'Crouch'
$script:confirmed = 0
$script:cancelled = 0
$vm.add_OnConfirmed([Action]{$script:confirmed++})
$vm.add_OnCancelled([Action]{$script:cancelled++})
$vm.ExecuteConfirm()
$vm.ExecuteCancel()
Assert-SbtCheck ($script:confirmed -eq 1 -and $script:cancelled -eq 1) 'Confirm and cancel events'
for ($i=0; $i -lt 10; $i++) { $vm.ExecuteScrollRight() }
Assert-SbtCheck ($vm.SelectedFormationIndex -eq 7) 'Last formation'
$flags = [Reflection.BindingFlags]'Static,NonPublic'
$t = $asm.GetType('SoldierBehaviorTweaks.CrouchedCapsuleTweaker',$true)
$monster = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([TaleWorlds.Core.Monster])
foreach ($key in 'StringId','MonsterUsage') {
    $monster.GetType().GetProperty($key).GetSetMethod($true).Invoke($monster,@('human'))
}
$should = $t.GetMethod('ShouldPatchMonster',$flags)
Assert-SbtCheck ($should.Invoke($null,@($monster))) 'Dummy human eligible'
Assert-SbtCheck ($t.GetMethod('PatchMonster',$flags).Invoke($null,@($monster))) 'Capsule setters'
$z = [TaleWorlds.Library.Vec3].GetField('z')
Assert-SbtCheck ($monster.CrouchedBodyCapsuleRadius -eq [float]0.37 -and $z.GetValue($monster.CrouchedBodyCapsulePoint1) -eq [float]1.1 -and $z.GetValue($monster.CrouchedBodyCapsulePoint2) -eq [float]0.45) 'Capsule dimensions'
Assert-SbtCheck (!$should.Invoke($null,@($monster))) 'No redundant patch'
