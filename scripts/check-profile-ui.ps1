param([switch]$ExerciseWorkflow)
$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$gameBin = $env:BannerlordGameBin
$modulesRoot = $env:BannerlordModulesRoot
if ($env:BannerlordGameRoot) {
    if (!$gameBin) { $gameBin = Join-Path $env:BannerlordGameRoot 'bin\Win64_Shipping_Client' }
    if (!$modulesRoot) { $modulesRoot = Join-Path $env:BannerlordGameRoot 'Modules' }
}
$paths = $null
$helper = Join-Path $repositoryRoot '..\scripts\Bannerlord.Workspace.ps1'
if (Test-Path -LiteralPath $helper) {
    . $helper
    $paths = Get-BannerlordPaths
    if ($paths.BannerlordGameBin) { $gameBin = $paths.BannerlordGameBin }
    if ($paths.BannerlordModulesRoot) { $modulesRoot = $paths.BannerlordModulesRoot }
}
if (!$gameBin -or !$modulesRoot) { throw 'Configure the workspace or set BannerlordGameRoot.' }
$formationBin = Join-Path $repositoryRoot 'FormationManager\bin\Release'
$classifierBin = Join-Path (Split-Path -Parent $repositoryRoot) 'Bannerlord-Troop-Classifier\TroopClassifier\bin\Release'
$sandboxBin = Join-Path $modulesRoot 'SandBox\bin\Win64_Shipping_Client'
$mcm = Join-Path $modulesRoot 'Bannerlord.MBOptionScreen\bin\Win64_Shipping_Client\MCMv5.dll'
$uiBin = Join-Path $modulesRoot 'Bannerlord.UIExtenderEx\bin\Win64_Shipping_Client'
$harmonyBin = Join-Path $modulesRoot 'Bannerlord.Harmony\bin\Win64_Shipping_Client'
if ($paths.MCMv5Path) { $mcm = $paths.MCMv5Path }
if ($paths.UIExtenderExPath) { $uiBin = Split-Path -Parent $paths.UIExtenderExPath }
if ($paths.HarmonyPath) { $harmonyBin = Split-Path -Parent $paths.HarmonyPath }
$dependencyRoots = @(
    $formationBin, $classifierBin, $gameBin,
    (Join-Path $modulesRoot 'Native\bin\Win64_Shipping_Client'),
    $sandboxBin, $uiBin, (Split-Path -Parent $mcm), $harmonyBin
)
$resolver = [ResolveEventHandler] {
    param($sender, $eventArgs)
    $simpleName = ([Reflection.AssemblyName]::new($eventArgs.Name)).Name + '.dll'
    foreach ($dependencyRoot in $dependencyRoots) {
        $candidate = Join-Path $dependencyRoot $simpleName
        if (Test-Path -LiteralPath $candidate) { return [Reflection.Assembly]::LoadFrom($candidate) }
    }
    return $null
}
[AppDomain]::CurrentDomain.add_AssemblyResolve($resolver)
try {
    $modAssembly = [Reflection.Assembly]::LoadFrom((Join-Path $formationBin 'FormationManager.dll'))
    $dialogType = $modAssembly.GetType('FormationManager.UI.ProfileDialogVM', $true)
    $rowType = $modAssembly.GetType('FormationManager.UI.ProfileDialogRowVM', $true)
    $checks = @(
        @{ Native='SandBox\GUI\Prefabs\Party\PartyTroopTuple.xml'; XPath="descendant::InventoryTupleExtensionControlsWidget[@Id='Extension']"; Extension='PartyTroopTupleRolePlanEditor.xml'; Type='FormationManager.UI.PartyCharacterVMMixin'; HeroRow=$true },
        @{ Native='Native\GUI\Prefabs\OrderOfBattle\OrderOfBattle.xml'; XPath='descendant::OrderOfBattleScreenWidget/Children'; Extension='OobProfileToolbar.xml'; Type='FormationManager.UI.OobProfileMixin' }
    )
    $boundMembers = 0
    function Assert-Bindings($document, $defaultType) {
        foreach ($attribute in $document.SelectNodes('//@*')) {
            $contextType = $defaultType
            if ($attribute.OwnerElement.SelectSingleNode('ancestor::ItemTemplate')) { $contextType = $rowType }
            if ($attribute.Value.StartsWith('@')) {
                $memberName = $attribute.Value.Substring(1)
                if (-not $contextType.GetProperty($memberName)) { throw "Missing property $($contextType.Name).$memberName" }
                $script:boundMembers++
            }
            if ($attribute.Name.StartsWith('Command.') -and -not $attribute.OwnerElement.HasAttribute('DataSource')) {
                if (-not $contextType.GetMethod($attribute.Value)) { throw "Missing command $($contextType.Name).$($attribute.Value)" }
                $script:boundMembers++
            }
        }
    }
    foreach ($check in $checks) {
        [xml]$native = Get-Content -LiteralPath (Join-Path $modulesRoot $check.Native) -Raw
        $targets = $native.SelectNodes($check.XPath)
        if ($targets.Count -ne 1) { throw "Profile insertion target must be unique: $($check.Native)" }
        [xml]$extension = Get-Content -LiteralPath (Join-Path $repositoryRoot ('FormationManager\GUI\PrefabExtensions\' + $check.Extension)) -Raw
        Assert-Bindings $extension ($modAssembly.GetType($check.Type, $true))
        if ($extension.SelectNodes('//FormationProfile.Dialog').Count -ne 0) { throw 'Modal must be loaded on its own focus layer, not embedded in a screen.' }
        foreach ($node in $extension.DocumentElement.ChildNodes) {
            if ($node -isnot [System.Xml.XmlElement]) { continue }
            $toolbar = $native.ImportNode($node, $true)
            if ($check.HeroRow) {
                $nativeExtension = $targets[0]
                $heroPatch = [Activator]::CreateInstance($modAssembly.GetType('FormationManager.UI.PartyTroopTupleRolePlanEditorPatch', $true))
                if ($heroPatch.Type.ToString() -ne 'Append' -or $nativeExtension.ParentNode.ParentNode.LocalName -ne 'PartyTroopTupleButtonWidget') { throw 'The combined panel must be a sibling of the native Hero row extension.' }
                $profileControls = $toolbar.SelectSingleNode('Children/Widget[@Id="FormationProfileToolbar"]')
                $roleSave = $toolbar.SelectSingleNode('Children/ButtonWidget[@Command.Click="ExecuteSaveRolePlan"]')
                if ($toolbar.IsVisible -ne '@IsRolePlanEditorVisible' -or $null -eq $profileControls -or $profileControls.IsVisible -ne '@IsHeroProfileToolbarVisible' -or $null -eq $roleSave) { throw 'The Hero panel must contain both profile controls and role plans with their expected visibility.' }
                foreach ($action in @('Save', 'Clear', 'Restore')) {
                    $button = $toolbar.SelectSingleNode("Children/ButtonWidget[@Command.Click='Execute${action}RolePlan']")
                    if ($null -eq $button -or $button.HasAttribute('IsVisible') -or $button.IsEnabled -ne "@Can${action}RolePlan") { throw "The $action role action must stay visible and use enabled state." }
                }
                if ([int]$profileControls.SuggestedHeight -gt [int]$roleSave.MarginTop) { throw 'Profile controls overlap the role actions.' }
                $settingsType = $modAssembly.GetType('FormationManager.Settings', $true)
                $mcmRoles = foreach ($property in $settingsType.GetProperties()) {
                    $attributes = $property.GetCustomAttributesData()
                    $group = $attributes | Where-Object { $_.AttributeType.Name -eq 'SettingPropertyGroupAttribute' }
                    if ($null -eq $group -or ($group.ConstructorArguments[0].Value -replace '\{=fm_[^}]+\}', '') -notlike 'Deployment/Role Defaults/*') { continue }
                    $slider = $attributes | Where-Object { $_.AttributeType.Name -eq 'SettingPropertyIntegerAttribute' }
                    if ($null -eq $slider) { continue }
                    [pscustomobject]@{
                        Label = $slider.ConstructorArguments[0].Value -replace '^\{=fm_[^}]+\}', '' -replace ' Formation$', ''
                        Group = ($group.NamedArguments | Where-Object MemberName -eq 'GroupOrder').TypedValue.Value
                        Order = ($slider.NamedArguments | Where-Object MemberName -eq 'Order').TypedValue.Value
                    }
                }
                $mcmLabels = ($mcmRoles | Sort-Object Group, Order).Label
                $partyType = $modAssembly.GetType($check.Type, $true)
                $partyMixin = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($partyType)
                $partyLabels = $toolbar.SelectNodes('Children/ListPanel/Children/Widget/Children/TextWidget[@Text]') | ForEach-Object {
                    $partyType.GetProperty($_.Text.Substring(1)).GetValue($partyMixin)
                }
                if ($partyLabels.Count -eq 0 -or ($partyLabels -join '|') -ne ($mcmLabels -join '|')) {
                    throw "Party roles must match MCM labels and order. Party: $($partyLabels -join ', '). MCM: $($mcmLabels -join ', ')."
                }
                [void]$nativeExtension.ParentNode.InsertAfter($toolbar, $nativeExtension)
            } else {
                [void]$targets[0].AppendChild($toolbar)
            }
        }
    }
    $oobMixin = $modAssembly.GetType('FormationManager.UI.OobProfileMixin', $true)
    $oobAttribute = $oobMixin.GetCustomAttributes($false) | Where-Object { $_.GetType().Name -eq 'ViewModelMixinAttribute' }
    $sandboxVmAssembly = [Reflection.Assembly]::LoadFrom((Join-Path $sandboxBin 'SandBox.ViewModelCollection.dll'))
    $campaignOobVm = $sandboxVmAssembly.GetType('SandBox.ViewModelCollection.SPOrderOfBattleVM', $true)
    if (-not $oobAttribute.HandleDerived -or -not $oobMixin.BaseType.GetGenericArguments()[0].IsAssignableFrom($campaignOobVm)) {
        throw 'The OOB profile mixin must cover the derived campaign deployment view model.'
    }
    [xml]$dialogXml = Get-Content -LiteralPath (Join-Path $repositoryRoot 'FormationManager\GUI\Prefabs\FormationProfile.Dialog.xml') -Raw
    Assert-Bindings $dialogXml $dialogType
    [xml]$advancedEditor = Get-Content -LiteralPath (Join-Path $repositoryRoot 'FormationManager\GUI\PrefabExtensions\PartyTroopTupleCustomSplitEditor.xml') -Raw
    Assert-Bindings $advancedEditor ($modAssembly.GetType('FormationManager.UI.PartyCharacterVMMixin', $true))
    $advancedActions = $advancedEditor.SelectNodes('/Prefab/Widget/Children/ListPanel/Children/ListPanel/Children/ButtonWidget[contains(@Command.Click, "AdvancedFormationPlan")]')
    if ($advancedActions.Count -ne 3 -or @($advancedActions | Where-Object { $_.HasAttribute('IsVisible') -or -not $_.HasAttribute('IsEnabled') }).Count -ne 0) {
        throw 'Save, Clear and Restore must stay visible and use enabled bindings.'
    }
    if ($dialogXml.SelectNodes('//ScrollablePanel').Count -ne 1) { throw 'The shared dialog must have one scrollable review list.' }
    $footer = $dialogXml.SelectSingleNode('//Widget[@Id="ProfileFooter"]')
    if ($null -eq $footer -or $footer.VerticalAlignment -ne 'Bottom' -or $footer.SelectSingleNode('ancestor::ScrollablePanel')) {
        throw 'Profile actions must stay below and outside the scrolling review.'
    }
    $reviewPanel = $dialogXml.SelectSingleNode('//ScrollablePanel')
    if ($reviewPanel.VerticalScrollbar -ne '..\Scrollbar\Scrollbar' -or -not $reviewPanel.ParentNode.SelectSingleNode('Standard.VerticalScrollbar[@Id="Scrollbar"]')) { throw 'The review panel must reference the scrollbar prefab beside it and reach its inner ScrollbarWidget.' }
    [xml]$scrollbarPrefab = Get-Content -LiteralPath (Join-Path $modulesRoot 'Native\GUI\Prefabs\Standard\Standard.VerticalScrollbar.xml') -Raw
    if (-not $scrollbarPrefab.SelectSingleNode('/Prefab/Window/Widget/Children/ScrollbarWidget[@Id="Scrollbar"]')) { throw 'The installed standard scrollbar prefab has no matching ScrollbarWidget.' }
    if ($reviewPanel.ClipRect -ne 'ClipRect' -or $reviewPanel.InnerPanel -ne 'ClipRect\RowsList' -or -not $reviewPanel.SelectSingleNode('Children/Widget[@Id="ClipRect" and @ClipContents="true"]/Children/NavigatableListPanel[@Id="RowsList" and @HeightSizePolicy="CoverChildren"]')) { throw 'The clipped review list must expand to the full height of its rows.' }
    if ($dialogXml.SelectNodes('//ButtonWidget[@IsVisible="@IsSelectable"]').Count -ne 1 -or $dialogXml.SelectNodes('//TextWidget[@IsVisible="@IsInformational"]').Count -ne 1) { throw 'Library selections and informational rows need distinct presentation.' }
    if (-not $modAssembly.GetType('FormationManager.UI.ProfileModalLayer')) { throw 'Missing modal input layer.' }
    $nativePartyAssembly = [Reflection.Assembly]::LoadFrom((Join-Path $modulesRoot 'SandBox\bin\Win64_Shipping_Client\SandBox.GauntletUI.dll'))
    $shortcutType = $modAssembly.GetType('FormationManager.UI.ProfilePartyShortcutPatch',$true)
    $shortcutFlags = [Reflection.BindingFlags]'Public,NonPublic,Static,Instance'
    $target = $shortcutType.GetMethod('TargetMethod',$shortcutFlags).Invoke($null,$null)
    if ($target.Name -ne 'OnFrameTick' -or $target.DeclaringType.FullName -ne 'SandBox.GauntletUI.GauntletPartyScreen') { throw 'Shortcut guard must target the native Party frame input polling.' }
    $harmonyAssembly = [AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetName().Name -eq '0Harmony' } | Select-Object -First 1
    $readInstructions = $harmonyAssembly.GetType('HarmonyLib.PatchProcessor').GetMethods() | Where-Object { $_.Name -eq 'GetOriginalInstructions' -and -not $_.GetParameters()[1].ParameterType.IsByRef } | Select-Object -First 1
    $originalInstructions = $readInstructions.Invoke($null,[object[]]@($target.psobject.BaseObject,$null))
    $inputReads = @($originalInstructions | Where-Object { $_.operand -is [Reflection.MethodInfo] -and $_.operand.DeclaringType.FullName -eq 'TaleWorlds.InputSystem.InputContext' -and $_.operand.ReturnType -eq [bool] }).Count
    $rewriteArguments = [object[]]::new(1)
    $rewriteArguments[0] = $originalInstructions.psobject.BaseObject
    $rewritten = @($shortcutType.GetMethod('Transpiler',$shortcutFlags).Invoke($null,$rewriteArguments))
    $filteredReads = @($rewritten | Where-Object { $_.operand -is [Reflection.MethodInfo] -and $_.operand.Name -eq 'FilterInput' }).Count
    if ($inputReads -eq 0 -or $inputReads -ne $filteredReads) { throw 'Every native Party shortcut input read must be guarded without suppressing its frame update.' }
    Write-Output "Verified native Party shortcut rewrite: $filteredReads input reads guarded."
    $block = $shortcutType.GetField('_blockThisFrame',$shortcutFlags)
    $filter = $shortcutType.GetMethod('FilterInput',$shortcutFlags)
    try {
        $block.SetValue($null,$true)
        if ($filter.Invoke($null,[object[]]@($true))) { throw 'Party shortcut reached the underlying screen while modal.' }
        $block.SetValue($null,$false)
        if (-not $filter.Invoke($null,[object[]]@($true))) { throw 'Party shortcut did not resume after modal close.' }
    } finally { $block.SetValue($null,$false) }
    $classifier = [Reflection.Assembly]::LoadFrom((Join-Path $classifierBin 'TroopClassifier.dll'))
    if ($classifier.GetName().Version -lt [version]'0.4.0.0') { throw 'Troop Classifier 0.4.0 or newer is required.' }
    if (-not [Enum]::IsDefined($classifier.GetType('TroopClassifier.TroopRole', $true), 'Lancer')) { throw 'Missing Lancer role in the classifier build.' }
    foreach ($role in @('Slinger', 'MountedCrossbowman', 'MountedSlinger')) {
        if (-not [Enum]::IsDefined($classifier.GetType('TroopClassifier.TroopRole', $true), $role)) { throw "Missing $role role in the classifier build." }
    }
    if (-not $classifier.GetType('TroopClassifier.TroopRoleClassifier',$true).GetMethod('ClassifyAll')) { throw 'Missing classifier equipment-variant API.' }
    Write-Output "Profile UI contract validated: $boundMembers compiled property/command bindings, both native insertion targets, shared dialog, and classifier API."
    if ($ExerciseWorkflow) {
        $flags = [Reflection.BindingFlags]'Public,NonPublic,Static,Instance'
        $repositoryType = $modAssembly.GetType('FormationManager.Data.ProfileRepository',$true)
        $managerType = $modAssembly.GetType('FormationManager.Data.ProfileManager',$true)
        $fixtureDirectory = Join-Path $repositoryRoot ('.tmp\profile-ui-' + [Guid]::NewGuid().ToString('N'))
        $repository = $repositoryType.GetConstructors()[0].Invoke([object[]]@($fixtureDirectory.psobject.BaseObject,$null))
        $state = $repository.Activate('ui')
        $state.Working.Assignments['fixture'] = 0
        $original = $repository.SaveProfile('ui','Original',$null)
        $state = $repository.Activate('target')
        $state.Working.Assignments['fixture'] = 2
        $target = $repository.SaveProfile('target','Target',$null)
        $managerType.GetField('_repository',$flags).SetValue($null,$repository.psobject.BaseObject)
        $managerType.GetProperty('CampaignKey',$flags).GetSetMethod($true).Invoke($null,[object[]]@('ui'))
        $repository.Database.Profiles[$target].Configuration.Rules.Values['ArcherFormation'] = 7
        $repository.Database.Campaigns['ui'].UsesInstallWideRules = $false
        $repository.Database.Campaigns['ui'].Working.Rules.Values['ArcherFormation'] = 5
        $getProfile = $managerType.GetMethod('GetProfile',$flags)
        $library = $repository.Database.psobject.BaseObject
        $managerType.GetProperty('CampaignKey',$flags).GetSetMethod($true).Invoke($null,[object[]]@($null))
        $managerType.GetField('_repository',$flags).SetValue($null,$null)
        $battleConfiguration = $getProfile.Invoke($null,[object[]]@($target,$library))
        $blank = $getProfile.Invoke($null,[object[]]@($null,$library))
        if ($battleConfiguration.Assignments['fixture'] -ne 2 -or $blank.Assignments.Count) { throw 'Custom Battle profile or Blank failed.' }
        $battleConfiguration.Assignments['fixture'] = 3
        if ($library.Profiles[$target].Configuration.Assignments['fixture'] -ne 2) { throw 'Battle changes leaked into the saved profile.' }
        $managerType.GetField('_repository',$flags).SetValue($null,$repository.psobject.BaseObject)
        $managerType.GetProperty('CampaignKey',$flags).GetSetMethod($true).Invoke($null,[object[]]@('ui'))
        if ($battleConfiguration.Rules.Values.ContainsKey('ArcherFormation')) { throw 'Battle profile must use install-wide formation rules.' }
        $settings = [Activator]::CreateInstance($modAssembly.GetType('FormationManager.Settings',$true))
        if (-not $settings.UseTroopRoleDefaultsForMountChanges) { throw 'New MCM settings must use role defaults for mount changes.' }
        $classifierRole = $classifier.GetType('TroopClassifier.TroopRole', $true)
        $roleCatalog = $modAssembly.GetType('FormationManager.Data.TroopRoleCatalog', $true)
        $configuredFormation = $roleCatalog.GetMethod('GetConfiguredFormation')
        $settings.FootArcherFormation = 5
        $settings.HorseArcherRoleFormation = 7
        foreach ($entry in @(@('Slinger', 1, 6), @('MountedCrossbowman', 4, 8), @('MountedSlinger', 4, 3))) {
            $role = [Enum]::Parse($classifierRole, $entry[0])
            $property = $settings.GetType().GetProperty($entry[0] + 'Formation')
            $slider = $property.GetCustomAttributesData() | Where-Object { $_.AttributeType.Name -eq 'SettingPropertyIntegerAttribute' }
            if ($slider.ConstructorArguments[1].Value -ne 1 -or $slider.ConstructorArguments[2].Value -ne 8) {
                throw "The $role slider must offer formations 1 through 8."
            }
            if ($configuredFormation.Invoke($null, @($role, $settings)) -ne $entry[1]) { throw "Incorrect default for $role." }
            $settings.($entry[0] + 'Formation') = $entry[2]
            if ($configuredFormation.Invoke($null, @($role, $settings)) -ne $entry[2]) { throw "The $role formation setting was not applied." }
        }
        $mcmAssembly = [Reflection.Assembly]::LoadFrom($mcm)
        $discovererType = $mcmAssembly.GetType('MCM.Implementation.AttributeSettingsPropertyDiscoverer', $true)
        $discoverer = [Activator]::CreateInstance($discovererType, $true)
        $definitions = $discovererType.GetMethod('GetProperties').Invoke($discoverer, @($settings))
        $groupFactory = $mcmAssembly.GetType('MCM.Abstractions.SettingsUtils', $true).GetMethod('GetSettingsPropertyGroups')
        $groupArgs = [object[]]::new(2)
        $groupArgs[0] = [char]'/'
        $groupArgs[1] = $definitions
        $groups = $groupFactory.Invoke($null, $groupArgs)
        $orderArgs = [object[]]::new(2)
        $orderArgs[0] = $settings
        $orderArgs[1] = $groups
        $orderPatch = $modAssembly.GetType('FormationManager.Patches.McmGroupOrderPatch', $true)
        [void]$orderPatch.GetMethod('Postfix', $flags).Invoke($null, $orderArgs)
        $groups = $orderArgs[1]
        if ((($groups.GroupNameRaw -replace '\{=fm_[^}]+\}', '') -join '|') -ne 'General|Deployment|Mid-Battle Reassignment|Formation Plan Editor|Profiles') {
            throw "Unexpected MCM top-level order: $($groups.GroupNameRaw -join ', ')."
        }
        # MCM's SubGroups getter localizes names before it sorts. The headless fixture has no localization provider.
        $childrenField = $groups[1].GetType().GetField('subGroups', $flags)
        $deploymentGroups = $childrenField.GetValue($groups[1]) | Sort-Object Order
        $reassignmentGroups = $childrenField.GetValue($groups[2]) | Sort-Object Order
        if ((($deploymentGroups.GroupNameRaw -replace '\{=fm_[^}]+\}', '' -replace '^Deployment/', '') -join '|') -ne 'Role Defaults|Basic Formation Defaults' -or
            (($reassignmentGroups.GroupNameRaw -replace '\{=fm_[^}]+\}', '' -replace '^Mid-Battle Reassignment/', '') -join '|') -ne 'Mount Changes|Out of Ammo') {
            throw 'MCM subsections must follow the intended order.'
        }
        if ($settings.Id -ne 'FormationManager_v0_6' -or -not $settings.MountChangeReassignmentEnabled -or
            -not $settings.OutOfAmmoReassignmentEnabled -or $settings.HorseArcherRemountFormation -ne 4) {
            throw 'The v0.6 MCM namespace must start with the new reassignment defaults.'
        }
        $legacyPreset = @($settings.GetBuiltInPresets() | Where-Object Id -eq "legacy-rules-$target")
        if ($legacyPreset.Count -ne 1 -or $legacyPreset[0].LoadPreset().ArcherFormation -ne 7) { throw 'Legacy formation rules must be available through MCM presets.' }
        $campaignPreset = @($settings.GetBuiltInPresets() | Where-Object Id -eq 'legacy-campaign-rules-ui')
        if ($campaignPreset.Count -ne 1 -or $campaignPreset[0].LoadPreset().ArcherFormation -ne 5) { throw 'Legacy campaign rules must remain available as an MCM preset.' }

        $dialog = $dialogType.GetConstructors()[0].Invoke([object[]]@($null))
        $repository.Database.Campaigns['ui'].Working.Assignments['fixture'] = 4
        $dialogType.GetField('_selectedId',$flags).SetValue($dialog,$target.psobject.BaseObject)
        $dialogType.GetField('_selectedName',$flags).SetValue($dialog,'Target')
        $requestLoad = $dialogType.GetMethod('RequestLoad',$flags)
        [void]$requestLoad.Invoke($dialog,$null)
        if ($dialog.Title -ne 'Replace unsaved configuration?' -or $dialog.Rows.Count -eq 0) { throw 'Dirty replacement must show changes.' }
        $dialog.ExecuteCancel()
        if ($repository.Database.Campaigns['ui'].Working.Assignments['fixture'] -ne 4) { throw 'Cancel discarded edits.' }
        [void]$requestLoad.Invoke($dialog,$null)
        $dialog.ExecuteSecondary()
        if ($repository.Database.Campaigns['ui'].ProfileId -ne $target -or $repository.Database.Campaigns['ui'].HasLocalEdits) { throw 'Discard and load failed.' }
        $repository.Database.Campaigns['ui'].Working.Assignments['fixture'] = 6
        $dialog.OpenSave($true,$null)
        $dialog.Name = 'Copy'
        $dialog.ExecutePrimary()
        $copy = $repository.Database.Campaigns['ui'].ProfileId
        if ($copy -eq $target -or $repository.Database.Profiles[$target].Configuration.Assignments['fixture'] -ne 2) { throw 'Save as modified the original.' }
        $dialog.OpenSave($false,$null)
        if ($dialog.Message -ne 'No changes to save.' -or $dialog.ShowSaveWarningToggle -or $repository.Database.Profiles[$copy].Revision -ne 1) { throw 'Unchanged save must not warn or create a revision.' }
        if ($dialog.HasRows -or $dialog.HasScrollbar) { throw 'Empty no-op dialog must not reserve a review list or scrollbar.' }
        $dialog.ExecuteCancel()
        $repository.Database.Campaigns['ui'].Working.Assignments['fixture'] = 7
        $dialog.OpenSave($false,$null)
        if ($dialog.Title -ne 'Overwrite shared profile?' -or -not $dialog.ShowSaveWarningToggle) { throw 'Missing shared overwrite warning.' }
        $dialog.DontShowAgain = $true
        if (-not $dialog.DontShowAgain) { throw 'Warning toggle did not update.' }
        $dialog.ExecuteCancel()
        if ($repository.Database.Profiles[$copy].Revision -ne 1) { throw 'Cancel overwrote the shared profile.' }
        $repository.Database.Campaigns['ui'].Working.Assignments['fixture'] = 7
        $dialogType.GetField('_selectedId',$flags).SetValue($dialog,$original.psobject.BaseObject)
        $dialogType.GetField('_selectedName',$flags).SetValue($dialog,'Original')
        [void]$requestLoad.Invoke($dialog,$null)
        $dialog.ExecutePrimary()
        if ($dialog.Title -ne 'Overwrite shared profile?') { throw 'Save and load skipped overwrite confirmation.' }
        $dialog.ExecutePrimary()
        if ($repository.Database.Profiles[$copy].Configuration.Assignments['fixture'] -ne 7 -or
            $repository.Database.Campaigns['ui'].ProfileId -ne $original -or $dialog.IsOpen) { throw 'Save and load continuation failed.' }
        $script:noopContinued = $false
        $continuation = [Action] { $script:noopContinued = $true }
        $originalRevision = $repository.Database.Profiles[$original].Revision
        $dialog.OpenSave($false,$continuation)
        if (-not $script:noopContinued -or $repository.Database.Profiles[$original].Revision -ne $originalRevision) { throw 'No-op save must preserve the continuation without making a new revision.' }
        $dialog.OpenLibrary()
        if (-not $dialog.ShowLibraryTools -or $dialog.CanManageSelectedProfile) { throw 'Import must be available in the library, and Blank must protect profile actions.' }
        $dialog.ExecutePrimary()
        if ($dialog.Title -notlike '*Blank*' -or $dialog.Message -notlike '*clears*' -or -not $dialog.Rows[0].IsHeading -or -not $dialog.HasBack -or $dialog.ShowLibraryTools) { throw 'Blank preview must explain the clearing effect and offer Back.' }
        $dialog.ExecuteSecondary()
        if ($dialog.Title -ne 'Formation profiles' -or $dialog.HasBack) { throw 'Back must return to the library.' }
        $originalName = $repository.Database.Profiles[$original].Name
        for ($index = 0; $index -lt $dialog.Rows.Count; $index++) {
            if ($dialog.Rows[$index].Text -eq $originalName) { $dialog.Rows[$index].ExecuteSelect(); break }
        }
        if (-not $dialog.CanManageSelectedProfile) { throw "Selecting a named profile must enable sharing and deletion. Rows: $(for ($i = 0; $i -lt $dialog.Rows.Count; $i++) { $dialog.Rows[$i].Text })" }
        $dialog.ExecutePrimary()
        if (-not $dialog.Title.Contains($originalName) -or -not $dialog.HasBack) { throw 'The named profile must open its review.' }
        $dialog.ExecuteSecondary()
        $dialog.ExecuteViewCurrentCampaign()
        if ($dialog.Title -ne 'Current campaign' -or $dialog.HasPrimary -or -not $dialog.HasBack -or $dialog.Rows.Count -lt 20) { throw 'The library must offer a read-only campaign settings view.' }
        $dialog.ExecuteSecondary()
        if (-not $dialog.CanManageSelectedProfile) { throw 'Returning to the library must keep the selected profile.' }
        $originalAssignment = $repository.Database.Profiles[$original].Configuration.Assignments['fixture']
        $countBeforeImport = $repository.Database.Profiles.Count
        [void]$dialogType.GetMethod('ImportCode',$flags).Invoke($dialog,@($repository.ExportShareCode($original)))
        if ($dialog.Title -ne 'Profile imported' -or $repository.Database.Profiles.Count -ne ($countBeforeImport + 1) -or
            $repository.Database.Profiles[$original].Configuration.Assignments['fixture'] -ne $originalAssignment) { throw 'Import must add a new profile and preserve the original.' }
        $dialog.ExecuteSecondary()
        for ($index = 0; $index -lt $dialog.Rows.Count; $index++) {
            if ($dialog.Rows[$index].Text -eq $originalName) { $dialog.Rows[$index].ExecuteSelect(); break }
        }
        $dialog.ExecuteConfirmDelete()
        if ($dialog.Title -notlike 'Delete*' -or -not $repository.Database.Profiles.ContainsKey($original)) { throw 'Delete must ask for confirmation.' }
        $assignmentBeforeDelete = $repository.Database.Campaigns['ui'].Working.Assignments['fixture']
        $dialog.ExecutePrimary()
        if ($repository.Database.Profiles.ContainsKey($original) -or $repository.Database.Campaigns['ui'].Working.Assignments['fixture'] -ne $assignmentBeforeDelete) { throw "Deleting a profile must keep the campaign assignments. Title=$($dialog.Title) Message=$($dialog.Message)" }
        $dialog.ExecuteCancel()
        $longState = $repository.Activate('long-review')
        foreach ($index in 1..64) {
            $longState.Working.Assignments[('review-troop-{0:D2}' -f $index)] = $index % 8
        }
        [void]$repository.SaveProfile('long-review', 'Long review fixture', $null)
        $dialog.OpenLibrary()
        for ($index = 0; $index -lt $dialog.Rows.Count; $index++) {
            if ($dialog.Rows[$index].Text -eq 'Long review fixture') { $dialog.Rows[$index].ExecuteSelect(); break }
        }
        $dialog.ExecutePrimary()
        if ($dialog.Title -notlike '*Long review fixture*' -or -not $dialog.HasScrollbar -or $dialog.Rows.Count -lt 64 -or
            $dialog.ReviewHeight -ne 532 -or -not $dialog.HasBack -or $dialog.PrimaryText -ne 'Load profile') {
            throw 'A long profile must keep every review row, enable its scrollbar, and preserve the footer actions.'
        }
        $dialog.ExecuteCancel()
        Write-Output 'Actual compiled dialog workflows passed, including inline profile actions, import, delete confirmation, and long reviews.'
    }
}
finally { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolver) }
