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
foreach ($name in 'TaleWorlds.Library','TaleWorlds.Core','TaleWorlds.MountAndBlade','TaleWorlds.ScreenSystem','TaleWorlds.Engine.GauntletUI') {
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

# These checks exercise the same decision methods as the mission behaviors, without native pointers.
$orders = $asm.GetType('SoldierBehaviorTweaks.SiegeOptimizationBehavior',$true).GetMethod('IsGuidanceOrder',$flags)
foreach ($case in @(@('Charge',4,$true),@('ChargeWithTarget',5,$true),@('Advance',12,$false),@('AttackEntity',40,$true))) {
    $order = [Enum]::Parse([TaleWorlds.MountAndBlade.OrderType],$case[0])
    Assert-SbtCheck ([int]$order -eq $case[1] -and $orders.Invoke($null,@($order)) -eq $case[2]) "Siege order $order"
}

$helper = $asm.GetType('SoldierBehaviorTweaks.MissionBehaviorHelper',$true)
$resolve = $helper.GetMethod('ResolveStrategy',$flags)
$normal = [SoldierBehaviorTweaks.ConflictStrategy]::Default
$priority = [SoldierBehaviorTweaks.ConflictStrategy]::Override
$defer = [SoldierBehaviorTweaks.ConflictStrategy]::Yield
foreach ($mode in @($normal,$priority,$defer)) {
    Assert-SbtCheck ($resolve.Invoke($null,@($mode,$false)) -eq $normal) "No conflict, $mode"
    Assert-SbtCheck ($resolve.Invoke($null,@($mode,$true)) -eq $mode) "Conflict, $mode"
}

$pref = $asm.GetType('SoldierBehaviorTweaks.WeaponPreference',$true)
$instanceFlags = [Reflection.BindingFlags]'Instance,NonPublic'
$decide = $pref.GetMethod('Decide',$instanceFlags)
$issued = $pref.GetMethod('Issued',$instanceFlags)
$score = $pref.GetMethod('DefenseScore',$flags)
$shieldChoice = $pref.GetMethod('UseShield',$flags)
Assert-SbtCheck (!$shieldChoice.Invoke($null,@(0,$false,$true))) 'Reject broken shields'
Assert-SbtCheck ($shieldChoice.Invoke($null,@(1,$false,$false))) 'Allow a damaged but usable shield'
Assert-SbtCheck (!$shieldChoice.Invoke($null,@(100,$true,$false))) 'Keep an existing usable shield'
$state = [Activator]::CreateInstance($pref,$true)
$actionType = $asm.GetType('SoldierBehaviorTweaks.WeaponAction',$true)
$attack = [Enum]::Parse($actionType,'Attack')
$defend = [Enum]::Parse($actionType,'Defend')
function Assert-WeaponDecision($expected,$near,$inside,$hold,$two,$shield,$mode,[float]$time,$description) {
    $actual = $decide.Invoke($state,@($near,$inside,$hold,$two,$shield,$mode,$time))
    Assert-SbtCheck ($actual.ToString() -eq $expected) "$description (got $actual)"
}
Assert-WeaponDecision Keep $true $true $false $false $true $defer 0 'Yield blocks attack'
Assert-WeaponDecision Attack $true $true $true $false $true $normal 0 'Melee wins over hold fire'
$issued.Invoke($state,@($attack,[float]0))
Assert-WeaponDecision Keep $false $true $false $true $false $normal 1 'No oscillation inside release band'
Assert-WeaponDecision Keep $false $true $true $true $false $normal 2 'Hold fire preserves melee until disengagement'
Assert-WeaponDecision Defend $false $false $false $true $false $normal 3 'Exit requests shield before attack cooldown'
$issued.Invoke($state,@($defend,[float]3))
Assert-WeaponDecision Keep $false $false $false $true $false $normal 4 'Avoid defensive retry spam'
Assert-WeaponDecision Keep $true $true $false $false $true $normal 5 'Attack cooldown'
Assert-WeaponDecision Attack $true $true $false $false $true $normal 12 'Re-enter after cooldown'
$issued.Invoke($state,@($attack,[float]12))
Assert-WeaponDecision Keep $true $true $false $false $true $priority 13 'Override respects retry limit'
Assert-WeaponDecision Keep $true $true $false $false $true $normal 25 'Default respects AI choice until exit'
Assert-WeaponDecision Attack $true $true $false $false $true $priority 25 'Override can regain weapon'
Assert-WeaponDecision Keep $false $false $false $false $true $normal 26 'No redundant equip'
Assert-WeaponDecision Attack $true $true $false $false $true $normal 27 'Exit clears lockout'
Assert-SbtCheck ($score.Invoke($null,@($false,$true,$false,1,$true)) -gt $score.Invoke($null,@($true,$true,$true,1,$true))) 'Hold fire prefers sidearm'
Assert-SbtCheck ($score.Invoke($null,@($true,$false,$false,1,$true)) -gt $score.Invoke($null,@($false,$false,$true,1,$true))) 'Fire at will prefers throwing weapon'

Assert-SbtCheck ($score.Invoke($null,@($true,$false,$true,0,$true)) -lt 0) 'No empty throwing stack'
Assert-SbtCheck ($score.Invoke($null,@($false,$true,$true,1,$false)) -lt 0) 'No two-handed usage with a shield'
$issued.Invoke($state,@($defend,[float]28))
$issued.Invoke($state,@($attack,[float]29))
Assert-WeaponDecision Defend $false $false $false $true $false $normal 30 'Fresh engagement allows immediate return to cover'
# Simulate native AI choosing two-handed again while waiting, both at distance and in the release band.
foreach ($mode in @($normal,$priority)) {
    foreach ($inside in @($false,$true)) {
        $state = [Activator]::CreateInstance($pref,$true)
        $requests = 0
        for ($i=0; $i -le 48; $i++) {
            $now = [float]($i * 0.75)
            $action = $decide.Invoke($state,@($false,$inside,$true,$true,$false,$mode,$now))
            if ($action -eq $defend) {
                $requests++
                $issued.Invoke($state,@($action,$now))
            }
        }
        Assert-SbtCheck ($requests -eq 1) "Hold fire, $mode, in band $inside, $requests shield request(s) in 36 s"
        Assert-WeaponDecision Keep $false $false $false $false $true $mode 37 'Order change while shielded'
        Assert-WeaponDecision Defend $false $inside $true $true $false $mode 38 'New hold order grants a fresh shield request'
    }
}
$state = [Activator]::CreateInstance($pref,$true)
Assert-WeaponDecision Attack $true $true $true $false $true $normal 0 'Enter melee on hold fire'
$issued.Invoke($state,@($attack,[float]0))
Assert-WeaponDecision Keep $false $true $true $true $false $normal 0.75 'No immediate shield after a single close sample'
Assert-WeaponDecision Keep $true $true $true $true $false $normal 1.5 'Keep two-handed on returning to close range'
Assert-WeaponDecision Defend $false $false $true $true $false $normal 2.25 'Shield when clear of the release band'
$issued.Invoke($state,@($defend,[float]2.25))
Assert-WeaponDecision Keep $false $true $true $true $false $normal 16 'Returning inside 8 m alone does not refresh cover'
Assert-WeaponDecision Attack $true $true $true $false $true $normal 17 'Second engagement can request two-handed'
$issued.Invoke($state,@($attack,[float]17))
Assert-WeaponDecision Keep $false $true $true $true $false $normal 18 'Second melee keeps its release band'
Assert-WeaponDecision Defend $false $false $true $true $false $normal 19 'Second disengagement refreshes cover'
$observe = $pref.GetMethod('ObserveOrder',$instanceFlags)
$canDefend = $pref.GetProperty('CanRequestHoldDefense',$instanceFlags)
$state = [Activator]::CreateInstance($pref,$true)
$observe.Invoke($state,@($true))
Assert-SbtCheck ($canDefend.GetValue($state)) 'Hold fire allows a first sidearm request'
Assert-SbtCheck ($score.Invoke($null,@($true,$true,$true,4,$true)) -lt 0 -and $score.Invoke($null,@($true,$true,$false,5,$true)) -lt 0) 'Neither javelin stack is a hold-fire sidearm'
Assert-SbtCheck ($score.Invoke($null,@($false,$true,$false,1,$true)) -ge 0) 'Real one-handed axe remains eligible'
$issued.Invoke($state,@($defend,[float]0))
$observe.Invoke($state,@($true))
Assert-SbtCheck (!$canDefend.GetValue($state)) 'Same order cannot restart sidearm switching'
$observe.Invoke($state,@($false))
Assert-SbtCheck (!$canDefend.GetValue($state)) 'Fire at will ends sidearm intervention'
$observe.Invoke($state,@($true))
Assert-SbtCheck ($canDefend.GetValue($state)) 'Next hold order can equip sidearm again'
$tryRanged = $pref.GetMethod('TryRequestRanged',$instanceFlags)
Assert-SbtCheck ($null -ne $tryRanged) 'Throwing correction has a per-agent gate'
$gripWrites = 0
$sidearmRequests = 0
for ($i=0; $i -le 48; $i++) {
    # Same javelin stays equipped. Native AI alternates between melee and throwing grips.
    $observe.Invoke($state,@($true))
    if ($i % 2 -ne 0) { continue }
    $now = [float]($i * 0.75)
    if ($tryRanged.Invoke($state,@($now))) { $gripWrites++ }
    if ($canDefend.GetValue($state)) {
        $sidearmRequests++
        $issued.Invoke($state,@($defend,$now))
    }
}
Assert-SbtCheck ($gripWrites -eq 0) 'Hold fire never forces the same javelin back to throwing grip'
Assert-SbtCheck ($sidearmRequests -eq 1) 'Grip changes do not rearm hold-fire sidearm requests'
$state = [Activator]::CreateInstance($pref,$true)
$observe.Invoke($state,@($false))
Assert-SbtCheck ($tryRanged.Invoke($state,@([float]1.5))) 'Fire at will permits the first throwing correction'
$repeated = 0
for ($i=1; $i -le 48; $i++) {
    if ($tryRanged.Invoke($state,@([float](1.5 + 0.75 * $i)))) { $repeated++ }
}
Assert-SbtCheck ($repeated -eq 0) 'Continuous AI reversals do not restart throwing corrections'
Assert-SbtCheck ($tryRanged.Invoke($state,@([float]40.5))) 'A quiet interval allows a new throwing correction'
$observe.Invoke($state,@($true))
$observe.Invoke($state,@($false))
Assert-SbtCheck ($tryRanged.Invoke($state,@([float]41))) 'Changing the firing order resets the throwing gate'
$allows = $asm.GetType('SoldierBehaviorTweaks.AutoMeleeWeaponSwitch',$true).GetMethod('AllowsWeaponChange',$flags)
foreach ($name in 'ReadyRanged','ReleaseThrowing','ReleaseRanged','Reload','ReadyMelee','ReleaseMelee','EquipUnequip','SwitchAlternative','StrikeHeavy') {
    $code = [Enum]::Parse([TaleWorlds.MountAndBlade.Agent+ActionCodeType],$name)
    Assert-SbtCheck (!$allows.Invoke($null,@($code))) "No weapon write during $name"
}
Assert-SbtCheck ($allows.Invoke($null,@([TaleWorlds.MountAndBlade.Agent+ActionCodeType]::Idle))) 'Idle agents can switch'
# Both uninitialized agents have index zero. Only managed identity and cached marks are used.
$marks = [SoldierBehaviorTweaks.AgentMarkingSystem]::new()
$oldAgent = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([TaleWorlds.MountAndBlade.Agent])
$newAgent = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([TaleWorlds.MountAndBlade.Agent])
$idx = $newAgent.Index
$marks.ActiveAgentsByIndex.Add($idx,$newAgent)
[void]$marks.WeaponRelevantAgentIndices.Add($idx)
[void]$marks.TwoHandedShieldAgentIndices.Add($idx)
[void]$marks.CavalryAgentIndices.Add($idx)
$marks.OnAgentDeleted($oldAgent)
Assert-SbtCheck ($marks.ActiveAgentsByIndex.ContainsKey($idx) -and $marks.WeaponRelevantAgentIndices.Contains($idx) -and $marks.TwoHandedShieldAgentIndices.Contains($idx) -and $marks.CavalryAgentIndices.Contains($idx)) 'Delayed delete preserves reinforcement marks'
$marks.OnAgentDeleted($newAgent)
$marks.OnAgentDeleted($newAgent)
Assert-SbtCheck ($marks.ActiveAgentsByIndex.Count -eq 0 -and $marks.WeaponRelevantAgentIndices.Count -eq 0 -and $marks.TwoHandedShieldAgentIndices.Count -eq 0 -and $marks.CavalryAgentIndices.Count -eq 0) 'Deletion clears all marks and is idempotent'
$crouch = [SoldierBehaviorTweaks.CrouchToggleBehavior]::new()
$setCrouch = $crouch.GetType().GetMethod('SetFormationCrouch',$instanceFlags)
$reset = $crouch.GetType().GetMethod('ResetCrouches',$instanceFlags)
$setCrouch.Invoke($crouch,@(2,$true))
Assert-SbtCheck ($crouch.IsFormationCrouchEnabled(2)) 'Crouch order recorded'
$reset.Invoke($crouch,$null)
$reset.Invoke($crouch,$null)
Assert-SbtCheck (!$crouch.IsFormationCrouchEnabled(2)) 'Disable clears orders, repeated cleanup is safe'
$setCrouch.Invoke($crouch,@(3,$true))
Assert-SbtCheck ($crouch.IsFormationCrouchEnabled(3) -and !$crouch.IsFormationCrouchEnabled(2)) 'Fresh order after re-enable'
$logType::AgentEvent('verify',$null,$null,'disabled')
Assert-SbtCheck (!$logType::CanWrite -and $logType::FilePath -eq '') 'Disabled agent events do not open a file'
