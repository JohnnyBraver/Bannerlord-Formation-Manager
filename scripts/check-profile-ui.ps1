param([switch]$ExerciseWorkflow)
$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$gameRoot = 'E:\SteamLibrary\steamapps\common\Mount & Blade II Bannerlord'
$gameBin = Join-Path $gameRoot 'bin\Win64_Shipping_Client'
$dependencyRoots = @(
    (Join-Path $repositoryRoot 'FormationManager\bin\Release'),
    (Join-Path (Split-Path -Parent $repositoryRoot) 'Bannerlord-Troop-Classifier\TroopClassifier\bin\Release'),
    $gameBin,
    (Join-Path $gameRoot 'Modules\Native\bin\Win64_Shipping_Client'),
    (Join-Path $gameRoot 'Modules\SandBox\bin\Win64_Shipping_Client'),
    (Join-Path $gameRoot 'Modules\Bannerlord.UIExtenderEx\bin\Win64_Shipping_Client'),
    (Join-Path $gameRoot 'Modules\Bannerlord.MBOptionScreen\bin\Win64_Shipping_Client'),
    (Join-Path $gameRoot 'Modules\Bannerlord.Harmony\bin\Win64_Shipping_Client')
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
    $modAssembly = [Reflection.Assembly]::LoadFrom((Join-Path $dependencyRoots[0] 'FormationManager.dll'))
    $dialogType = $modAssembly.GetType('FormationManager.UI.ProfileDialogVM', $true)
    $rowType = $modAssembly.GetType('FormationManager.UI.ProfileDialogRowVM', $true)
    $checks = @(
        @{ Native='Modules\SandBox\GUI\Prefabs\Party\PartyTroopTuple.xml'; XPath="descendant::InventoryTupleExtensionControlsWidget[@Id='Extension']"; Extension='PartyTroopTupleRolePlanEditor.xml'; Type='FormationManager.UI.PartyCharacterVMMixin'; HeroRow=$true },
        @{ Native='Modules\Native\GUI\Prefabs\OrderOfBattle\OrderOfBattle.xml'; XPath='descendant::OrderOfBattleScreenWidget/Children'; Extension='OobProfileToolbar.xml'; Type='FormationManager.UI.OobProfileMixin' }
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
        [xml]$native = Get-Content -LiteralPath (Join-Path $gameRoot $check.Native) -Raw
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
                [void]$nativeExtension.ParentNode.InsertAfter($toolbar, $nativeExtension)
            } else {
                [void]$targets[0].AppendChild($toolbar)
            }
        }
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
    $reviewPanel = $dialogXml.SelectSingleNode('//ScrollablePanel')
    if ($reviewPanel.VerticalScrollbar -ne '..\Scrollbar\Scrollbar' -or -not $reviewPanel.ParentNode.SelectSingleNode('Standard.VerticalScrollbar[@Id="Scrollbar"]')) { throw 'The review panel must reference the scrollbar prefab beside it and reach its inner ScrollbarWidget.' }
    [xml]$scrollbarPrefab = Get-Content -LiteralPath (Join-Path $gameRoot 'Modules\Native\GUI\Prefabs\Standard\Standard.VerticalScrollbar.xml') -Raw
    if (-not $scrollbarPrefab.SelectSingleNode('/Prefab/Window/Widget/Children/ScrollbarWidget[@Id="Scrollbar"]')) { throw 'The installed standard scrollbar prefab has no matching ScrollbarWidget.' }
    if ($reviewPanel.ClipRect -ne 'ClipRect' -or $reviewPanel.InnerPanel -ne 'ClipRect\RowsList' -or -not $reviewPanel.SelectSingleNode('Children/Widget[@Id="ClipRect" and @ClipContents="true"]/Children/NavigatableListPanel[@Id="RowsList" and @HeightSizePolicy="CoverChildren"]')) { throw 'The clipped review list must expand to the full height of its rows.' }
    if ($dialogXml.SelectNodes('//ButtonWidget[@IsVisible="@IsSelectable"]').Count -ne 1 -or $dialogXml.SelectNodes('//TextWidget[@IsVisible="@IsInformational"]').Count -ne 1) { throw 'Library selections and informational rows need distinct presentation.' }
    if (-not $modAssembly.GetType('FormationManager.UI.ProfileModalLayer')) { throw 'Missing modal input layer.' }
    $nativePartyAssembly = [Reflection.Assembly]::LoadFrom((Join-Path $gameRoot 'Modules\SandBox\bin\Win64_Shipping_Client\SandBox.GauntletUI.dll'))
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
    $classifier = [Reflection.Assembly]::LoadFrom((Join-Path $dependencyRoots[1] 'TroopClassifier.dll'))
    if (-not [Enum]::IsDefined($classifier.GetType('TroopClassifier.TroopRole', $true), 'Lancer')) { throw 'Missing Lancer role in the classifier build.' }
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
        $battleConfiguration = $managerType.GetMethod('GetProfile',$flags).Invoke($null,[object[]]@($target))
        if ($battleConfiguration.Rules.Values.ContainsKey('ArcherFormation')) { throw 'Battle profile must use install-wide formation rules.' }
        $settings = [Activator]::CreateInstance($modAssembly.GetType('FormationManager.Settings',$true))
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
        $dialog.ExecuteToggleWarning()
        if (-not $dialog.DontShowAgain -or -not $dialog.SaveWarningLabel.StartsWith('[x]')) { throw 'Warning toggle did not update.' }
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
        $dialog.ExecutePrimary()
        if ($dialog.Title -notlike '*Blank*' -or $dialog.Message -notlike '*clears*' -or -not $dialog.Rows[0].IsHeading -or -not $dialog.HasBack) { throw 'Blank preview must explain the clearing effect and offer Back.' }
        $dialog.ExecuteSecondary()
        if ($dialog.Title -ne 'Formation profiles' -or $dialog.HasBack) { throw 'Back must return to the library.' }
        $dialogType.GetField('_selectedId',$flags).SetValue($dialog,$original.psobject.BaseObject)
        $dialogType.GetField('_selectedName',$flags).SetValue($dialog,'Original')
        $dialog.ExecutePrimary()
        if ($dialog.Title -notlike '*Original*' -or -not $dialog.HasBack) { throw 'The named profile must open its review.' }
        $dialog.ExecuteSecondary()
        $dialog.ExecuteSecondary()
        if ($dialog.PrimaryText -ne 'Import code' -or $dialog.Rows.Count -ne 3 -or $dialog.Rows[0].Text -ne 'View current campaign' -or $dialog.Rows[1].Text -ne 'Copy share code') { throw 'Manage must offer campaign review, sharing and import.' }
        $dialog.Rows[0].ExecuteSelect()
        if ($dialog.Title -ne 'Current campaign' -or $dialog.HasPrimary -or -not $dialog.HasBack -or $dialog.Rows.Count -lt 20) { throw 'Manage must offer a read-only campaign settings view.' }
        $dialog.ExecuteSecondary()
        $dialog.Rows[2].ExecuteSelect()
        if ($dialog.Title -notlike 'Delete*' -or -not $repository.Database.Profiles.ContainsKey($original)) { throw 'Delete must ask for confirmation.' }
        $assignmentBeforeDelete = $repository.Database.Campaigns['ui'].Working.Assignments['fixture']
        $dialog.ExecutePrimary()
        if ($repository.Database.Profiles.ContainsKey($original) -or $repository.Database.Campaigns['ui'].Working.Assignments['fixture'] -ne $assignmentBeforeDelete) { throw "Deleting a profile must keep the campaign assignments. Title=$($dialog.Title) Message=$($dialog.Message)" }
        $dialog.ExecuteCancel()
        Write-Output 'Actual compiled dialog workflows passed, including profile management navigation and delete confirmation.'
    }
}
finally { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolver) }
