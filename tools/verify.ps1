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
Assert-SbtCheck ($props.Count -eq 16) 'MCM settings'
$defaults = [Activator]::CreateInstance($settings,$true)
Assert-SbtCheck ($defaults.EnablePerformanceStats -eq $false) 'Performance measurements off by default'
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
        Assert-SbtCheck ($requests -eq 0) "Hold fire, $mode, in band $inside, $requests shield request(s) in 36 s"
        Assert-WeaponDecision Keep $false $false $false $false $true $mode 37 'Order change while shielded'
        Assert-WeaponDecision Keep $false $inside $true $true $false $mode 38 'New hold order does not compete with a native two-handed selection'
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
$canSidearm = $pref.GetMethod('CanRequestSidearm',$instanceFlags)
$state = [Activator]::CreateInstance($pref,$true)
$observe.Invoke($state,@($true))
Assert-SbtCheck (!$canSidearm.Invoke($state,@($false))) 'A waiting javelin user keeps the native axe or javelin choice'
Assert-SbtCheck ($score.Invoke($null,@($true,$true,$true,4,$true)) -lt 0 -and $score.Invoke($null,@($true,$true,$false,5,$true)) -lt 0) 'Neither javelin stack is a hold-fire sidearm'
Assert-SbtCheck ($score.Invoke($null,@($false,$true,$false,1,$true)) -ge 0) 'Real one-handed axe remains eligible'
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
    if ($canSidearm.Invoke($state,@($false))) {
        $sidearmRequests++
        $issued.Invoke($state,@($defend,$now))
    }
}
Assert-SbtCheck ($gripWrites -eq 0) 'Hold fire never forces the same javelin back to throwing grip'
Assert-SbtCheck ($sidearmRequests -eq 0) 'Changing slots and grips while waiting never triggers an axe request'
Assert-SbtCheck ($canSidearm.Invoke($state,@($true))) 'At contact a real melee weapon can replace the javelin'
$issued.Invoke($state,@($defend,[float]37))
Assert-SbtCheck (!$canSidearm.Invoke($state,@($true))) 'Native reversal at contact cannot repeat the axe request'
$observe.Invoke($state,@($false))
Assert-SbtCheck (!$canSidearm.Invoke($state,@($true))) 'Fire at will does not ask for a sidearm'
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
foreach ($name in 'Guard','DefendShield','ReadyRanged','ReleaseThrowing','ReleaseRanged','Reload','ReadyMelee','ReleaseMelee','EquipUnequip','SwitchAlternative','StrikeHeavy') {
    $code = [Enum]::Parse([TaleWorlds.MountAndBlade.Agent+ActionCodeType],$name)
    Assert-SbtCheck (!$allows.Invoke($null,@($code))) "No weapon write during $name"
}
Assert-SbtCheck ($allows.Invoke($null,@([TaleWorlds.MountAndBlade.Agent+ActionCodeType]::Idle))) 'Idle agents can switch'
# No instantaneous client replication writes in AI equipment control.
$metadata = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($dll))
Assert-SbtCheck ($metadata -notmatch 'SetWieldedItemIndexAsClient|SetUsageIndexOfWeaponInSlotAsClient|StartSwitchingWeaponUsageIndexAsClient') 'AI never forces a client-side model or usage change'
Assert-SbtCheck ($metadata.Contains('TryToWieldWeaponInSlot')) 'Use a native weapon draw request'
$weaponBehavior = [SoldierBehaviorTweaks.AutoMeleeWeaponSwitch]
$hasInput = $weaponBehavior.GetMethod('HasWeaponInput',$flags)
foreach ($flag in 'Wield0','Wield1','Wield2','Wield3','Sheath0','Sheath1','ToggleAlternativeWeapon') {
    $inputFlag = [Enum]::Parse([TaleWorlds.MountAndBlade.Agent+EventControlFlag],"$flag, Run")
    Assert-SbtCheck ($hasInput.Invoke($null,@($inputFlag))) "Defer to native $flag input even before the animation starts"
}
Assert-SbtCheck (!$hasInput.Invoke($null,@([TaleWorlds.MountAndBlade.Agent+EventControlFlag]::Run))) 'Running alone does not block a draw'
$toggle = $weaponBehavior.GetMethod('CanToggleUsage',$flags)
Assert-SbtCheck ($toggle.Invoke($null,@(2,1,0)) -and $toggle.Invoke($null,@(2,0,1))) 'A paired grip change uses one alternative input'
Assert-SbtCheck (!$toggle.Invoke($null,@(3,1,0)) -and !$toggle.Invoke($null,@(2,0,0)) -and !$toggle.Invoke($null,@(1,0,1))) 'Do not guess a usage or toggle an already correct grip'
$expectShield = $pref.GetMethod('AwaitShield',$instanceFlags)
$waiting = $pref.GetMethod('WaitingForShield',$instanceFlags)
$takeShield = $pref.GetMethod('TakeShield',$instanceFlags)
$axe = [TaleWorlds.Core.EquipmentIndex]::Weapon0
$shield = [TaleWorlds.Core.EquipmentIndex]::Weapon1
$javelin = [TaleWorlds.Core.EquipmentIndex]::Weapon2
$none = [TaleWorlds.Core.EquipmentIndex]::None
$state = [Activator]::CreateInstance($pref,$true)
$observe.Invoke($state,@($true))
$expectShield.Invoke($state,@($axe,0,$shield,[float]1))
Assert-SbtCheck ($waiting.Invoke($state,@($false,[float]1.75))) 'Wait for the first native draw before considering the shield'
Assert-SbtCheck ($takeShield.Invoke($state,@($javelin,1,$none)) -eq $none) 'AI drew the melee javelin instead of the axe so cancel the shield'
Assert-SbtCheck ($takeShield.Invoke($state,@($axe,0,$none)) -eq $none) 'No delayed shield when the AI later picks an axe'
$expectShield.Invoke($state,@($axe,0,$shield,[float]1))
Assert-SbtCheck ($takeShield.Invoke($state,@($axe,1,$none)) -eq $none) 'A different grip cancels the shield'
$expectShield.Invoke($state,@($axe,0,$shield,[float]1))
Assert-SbtCheck ($takeShield.Invoke($state,@($axe,0,$shield)) -eq $none) 'Do not re-equip an existing shield'
$expectShield.Invoke($state,@($axe,0,$shield,[float]1))
Assert-SbtCheck ($takeShield.Invoke($state,@($axe,0,$none)) -eq $shield -and $takeShield.Invoke($state,@($axe,0,$none)) -eq $none) 'Confirmed axe permits exactly one shield request'
$expectShield.Invoke($state,@($axe,0,$shield,[float]1))
Assert-SbtCheck (!$waiting.Invoke($state,@($true,[float]1.75))) 'Enemy returns before the draw completes'
$expectShield.Invoke($state,@($axe,0,$shield,[float]1))
Assert-SbtCheck (!$waiting.Invoke($state,@($false,[float]4))) 'Abandon an unconfirmed draw after three seconds'
$expectShield.Invoke($state,@($axe,0,$shield,[float]1))
$observe.Invoke($state,@($false))
Assert-SbtCheck (!$waiting.Invoke($state,@($false,[float]1.75))) 'Order change cancels the previous follow-up'
# A third usage can turn a thrust-only spear into a swingable one.
$weaponType = [TaleWorlds.MountAndBlade.MissionWeapon]
$usageType = [TaleWorlds.Core.WeaponComponentData]
$usageField = $weaponType.GetField('_weapons',$instanceFlags)
$usages = [Activator]::CreateInstance($usageField.FieldType)
$dummyWeapon = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($weaponType)
$usageField.SetValue($dummyWeapon,$usages)
$thrustOnly = [SoldierBehaviorTweaks.AgentMarkingSystem].GetMethod('IsThrustOnlyPolearm',$flags)
Assert-SbtCheck (!$thrustOnly.Invoke($null,@($dummyWeapon))) 'No usages is not a thrust-only polearm'
foreach ($damage in 0,0,25) {
    $usage = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($usageType)
    $usageType.GetField('<WeaponClass>k__BackingField',$instanceFlags).SetValue($usage,[TaleWorlds.Core.WeaponClass]::OneHandedPolearm)
    $usageType.GetField('<SwingDamage>k__BackingField',$instanceFlags).SetValue($usage,$damage)
    $usages.Add($usage)
    Assert-SbtCheck ($thrustOnly.Invoke($null,@($dummyWeapon)) -eq ($damage -eq 0)) "Polearm checks all $($usages.Count) available usage(s)"
}

# Classify the three observed kits using real managed equipment slots.
$inspect = [SoldierBehaviorTweaks.AgentMarkingSystem].GetMethod('InspectEquipment',$flags)
$equipmentType = [TaleWorlds.MountAndBlade.MissionEquipment]
$equipment = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($equipmentType)
$slots = [Array]::CreateInstance($weaponType,4)
$equipmentType.GetField('_weaponSlots',$instanceFlags).SetValue($equipment,$slots)
$dummyItem = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([TaleWorlds.Core.ItemObject])
foreach ($third in 'TwoHandedAxe','Javelin','OneHandedPolearm','Bow') {
    $kit = @('SmallShield','OneHandedAxe',$third,'Javelin')
    if ($third -eq 'Bow') { $kit[3] = 'OneHandedSword' }
    for ($i=0; $i -lt 4; $i++) {
        $slot = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($weaponType)
        $weaponType.GetField('<Item>k__BackingField',$instanceFlags).SetValue($slot,$dummyItem)
        $list = [Activator]::CreateInstance($usageField.FieldType)
        $usage = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($usageType)
        $usageType.GetField('<WeaponClass>k__BackingField',$instanceFlags).SetValue($usage,[Enum]::Parse([TaleWorlds.Core.WeaponClass],$kit[$i]))
        $list.Add($usage)
        $usageField.SetValue($slot,$list)
        $slots[$i] = $slot
    }
    $arguments = @($equipment,$false,$false)
    $inspect.Invoke($null,$arguments)
    Assert-SbtCheck ($arguments[1] -eq ($third -ne 'Bow') -and $arguments[2] -eq ($third -eq 'TwoHandedAxe')) "Weapon mark routing for $third kit"
}
$slot.CurrentUsageIndex = 7
$slots[3] = $slot
$inspect.Invoke($null,$arguments)
Assert-SbtCheck (!$arguments[1] -and !$arguments[2]) 'An invalid current usage is skipped safely'

# Simulate the actual timers, independent of native mission state.
function Get-SbtCheckFrames($behavior, $fieldName, [int]$fps, [int]$seconds) {
    $clock = $behavior.GetType().GetField($fieldName,$instanceFlags).GetValue($behavior)
    $due = $clock.GetType().GetMethod('Due',$instanceFlags)
    $delta = @([float](1.0 / $fps))
    for ($frame=1; $frame -le $fps*$seconds; $frame++) {
        if ($due.Invoke($clock,$delta)) { $frame }
    }
}
foreach ($fps in 30,60,144) {
    $scans = @(Get-SbtCheckFrames ([SoldierBehaviorTweaks.AgentMarkingSystem]::new()) '_refresh' $fps 26)
    Assert-SbtCheck (($scans -join ',') -eq "$($fps*2),$($fps*14),$($fps*26)") "Only one refresh at 2, 14 and 26 seconds at $fps fps"
    $weapons = @(Get-SbtCheckFrames ([SoldierBehaviorTweaks.AutoMeleeWeaponSwitch]::new()) '_weaponCheck' $fps 15)
    $pickups = @(Get-SbtCheckFrames ([SoldierBehaviorTweaks.BannerPickupBehavior]::new()) '_pickupCheck' $fps 15)
    $overlap = @($weapons | Where-Object { $pickups -contains $_ })
    Assert-SbtCheck ($weapons.Count -eq 20 -and $pickups.Count -eq 20 -and !$overlap.Count) "Staggered pickup and weapon rounds at $fps fps"
}
$refresh = [SoldierBehaviorTweaks.AgentMarkingSystem].GetField('_refresh',$instanceFlags).GetValue([SoldierBehaviorTweaks.AgentMarkingSystem]::new())
$due = $refresh.GetType().GetMethod('Due',$instanceFlags)
Assert-SbtCheck (!$due.Invoke($refresh,@([float]0)) -and $due.Invoke($refresh,@([float]27)) -and !$due.Invoke($refresh,@([float]0.1))) 'Pause and long frames do not cause a catch-up burst'
$endMark = [SoldierBehaviorTweaks.AgentMarkingSystem].GetMethod('BatchEnd',$flags)
$cursor = 0
$batches = 0
while ($cursor -lt 1000) {
    $next = $endMark.Invoke($null,@(1000,$cursor))
    if ($next -le $cursor -or $next -gt ($cursor + 48)) { throw 'Invalid marking batch' }
    $cursor = $next
    $batches++
}
Assert-SbtCheck ($cursor -eq 1000 -and $batches -eq 21) '1000 agents refreshed over 21 frames without overshooting'

# Remove the candidates after snapshotting. No native agent lookup is safe or needed here.
$queue = [SoldierBehaviorTweaks.AutoMeleeWeaponSwitch]::new()
$queueType = $queue.GetType()
$begin = $queueType.GetMethod('BeginRound',$instanceFlags)
$processBatch = $queueType.GetMethod('ProcessBatch',$instanceFlags)
$marks = [SoldierBehaviorTweaks.AgentMarkingSystem]::new()
for ($n=0; $n -lt 300; $n++) {
    [void]$marks.TwoHandedShieldAgentIndices.Add($n)
    [void]$marks.WeaponRelevantAgentIndices.Add($n)
}
$begin.Invoke($queue,@($marks,$defaults))
$marks.TwoHandedShieldAgentIndices.Clear()
$marks.WeaponRelevantAgentIndices.Clear()
$queueList = $queueType.GetField('_candidates',$instanceFlags).GetValue($queue)
$cursorField = $queueType.GetField('_cursor',$instanceFlags)
Assert-SbtCheck ($queueList.Count -eq 600) 'Both weapon passes share a stable snapshot'
foreach ($expected in 128,256,384,512,600) {
    $processBatch.Invoke($queue,@($null,$marks,$defaults,$normal))
    Assert-SbtCheck ($cursorField.GetValue($queue) -eq $expected) "Weapon batch advances to $expected and skips removed soldiers"
}
Assert-SbtCheck ($queueList.Count -eq 0) 'Weapon snapshot released after the final batch'
for ($n=0; $n -lt 300; $n++) { [void]$marks.TwoHandedShieldAgentIndices.Add($n) }
$begin.Invoke($queue,@($marks,$defaults))
$marks.TwoHandedShieldAgentIndices.Clear()
$processBatch.Invoke($queue,@($null,$marks,$defaults,$normal))
$changed = $queueType.GetField('_changedThisRound',$instanceFlags).GetValue($queue)
for ($n=0; $n -lt 8; $n++) { [void]$changed.Add($n) }
$processBatch.Invoke($queue,@($null,$marks,$defaults,$normal))
Assert-SbtCheck ($queueList.Count -eq 0 -and $changed.Count -eq 8 -and $queueType.GetField('_nextCandidate',$instanceFlags).GetValue($queue) -eq 128) 'Eight-switch budget persists across frames and retains the rotation point'
$begin.Invoke($queue,@($marks,$defaults))
Assert-SbtCheck ($changed.Count -eq 0) 'A fresh round resets the weapon budget'

$timingType = $asm.GetType('SoldierBehaviorTweaks.BattleTiming',$true)
$workType = $asm.GetType('SoldierBehaviorTweaks.BattleWork',$true)
$ctor = $timingType.GetConstructor($instanceFlags,$null,[Type[]]@([bool]),$null)
$measure = $timingType.GetMethod('Measure',$instanceFlags)
$summary = $timingType.GetMethod('Summarize',$instanceFlags)
$timing = $ctor.Invoke(@($false))
$kind = [Enum]::Parse($workType,'Weapons')
$measure.Invoke($timing,@($kind)).Dispose()
Assert-SbtCheck ($null -eq $summary.Invoke($timing,$null)) 'Performance disabled collects no samples'
$timing = $ctor.Invoke(@($true))
foreach ($work in [Enum]::GetValues($workType)) { $measure.Invoke($timing,@($work)).Dispose() }
$measure.Invoke($timing,@($kind)).Dispose()
$report = $summary.Invoke($timing,$null)
Assert-SbtCheck ($report -match 'Weapons n=2 avg=.*ms max=.*ms at=' -and ([regex]::Matches($report,' n=')).Count -eq 7) 'Independent performance samples for spawn and the six periodic jobs'
Assert-SbtCheck ($null -eq $summary.Invoke($timing,$null) -and !$logType::CanWrite) 'Reporting starts a fresh window without enabling diagnostic logs'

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
