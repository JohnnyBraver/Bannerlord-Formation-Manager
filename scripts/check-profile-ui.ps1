param([switch]$ExerciseWorkflow)
$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$gameRoot = 'E:\SteamLibrary\steamapps\common\Mount & Blade II Bannerlord'
$gameBin = Join-Path $gameRoot 'bin\Win64_Shipping_Client'
$dependencyRoots = @(
    (Join-Path $repositoryRoot 'FormationManager\bin\Release'),
    (Join-Path (Split-Path -Parent $repositoryRoot) 'Bannerlord-Troop-Classifier\TroopClassifier\bin\Release'),
    $gameBin,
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
        @{ Native='Modules\SandBox\GUI\Prefabs\Party\PartyScreen.xml'; XPath="descendant::PartyScreenWidget[@Id='PartyScreen']/Children"; Extension='PartyProfileToolbar.xml'; Type='FormationManager.UI.PartyProfileMixin' },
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
            if ($attribute.Name.StartsWith('Command.')) {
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
        if ($extension.SelectNodes('//FormationProfile.Dialog').Count -ne 1) { throw 'Each screen must contain exactly one shared dialog.' }
        foreach ($node in $extension.DocumentElement.ChildNodes) {
            if ($node -is [System.Xml.XmlElement]) { [void]$targets[0].AppendChild($native.ImportNode($node,$true)) }
        }
    }
    [xml]$dialogXml = Get-Content -LiteralPath (Join-Path $repositoryRoot 'FormationManager\GUI\Prefabs\FormationProfile.Dialog.xml') -Raw
    Assert-Bindings $dialogXml $dialogType
    if ($dialogXml.SelectNodes('//ScrollablePanel').Count -ne 1) { throw 'The shared dialog must have one scrollable review list.' }
    $classifier = [Reflection.Assembly]::LoadFrom((Join-Path $dependencyRoots[1] 'TroopClassifier.dll'))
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
        Write-Output 'Actual compiled dialog workflows passed: dirty review, Cancel, Discard/load, Save as, shared overwrite confirmation, warning toggle, and Save/load continuation.'
    }
}
finally { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolver) }
