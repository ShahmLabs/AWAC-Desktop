<#
.SYNOPSIS
Edit AWAC controller startup and failure recovery.
.DESCRIPTION
Show the current policy and save a protected task backup before applying confirmed changes.
.EXAMPLE
Open the controller policy dialog in AWAC Desktop.
.NOTES
Name: Set-ControllerPolicy.ps1
Component: AWAC
Parameters: None
Maintainer: HomeLab
Execution: Application
Trigger: AWAC desktop settings
Dependencies: Windows PowerShell 5.1, Windows Forms and Task Scheduler
Permissions: Administrator
Inputs: Controller task settings and operator selections
Outputs: Updated task settings and backup XML
Logging: Dialog and protected AWAC State directory
ExitCodes: 0 success or cancellation, 1 failure
SideEffects: May change boot and restart policy
Recovery: Use the protected task backup if automatic rollback fails
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
function Message([string]$Text) { [void][System.Windows.Forms.MessageBox]::Show($Text,'AWAC controller policy') }
try {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not ([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Administrator approval required.' }
    # The GUI may inherit PowerShell 7 module paths from its launcher. This
    # helper runs in Windows PowerShell 5.1; use only its native module tree.
    if ($PSVersionTable.PSEdition -ne 'Desktop') { throw 'Expected Windows PowerShell Desktop.' }
    $env:PSModulePath = [IO.Path]::Combine($PSHOME,'Modules')
    Import-Module -Name ([IO.Path]::Combine($PSHOME,'Modules','ScheduledTasks','ScheduledTasks.psd1')) -ErrorAction Stop
    $name = 'StartController'
    $task = Get-ScheduledTask -TaskName $name -TaskPath '\HomeLab\Applications\AWAC\'
    $sid = if ($task.Principal.UserId -eq 'S-1-5-18') {'S-1-5-18'} else { ([Security.Principal.NTAccount]::new($task.Principal.UserId)).Translate([Security.Principal.SecurityIdentifier]).Value }
    if ($sid -ne 'S-1-5-18' -or $task.Principal.RunLevel -ne 'Highest') { throw 'Unexpected controller principal. Expected SYSTEM / Highest. No settings changed.' }
    if (-not $task.Settings.Enabled) { throw 'Controller task is disabled. Investigate before modifying recovery policy.' }
    $original = Export-ScheduledTask -TaskName $name -TaskPath '\HomeLab\Applications\AWAC\'
    $boot = @($task.Triggers | Where-Object {$_.CimClass.CimClassName -eq 'MSFT_TaskBootTrigger'})
    $form = New-Object System.Windows.Forms.Form
    $form.Text = 'AWAC | Administrator controller policy'
    $form.Size = New-Object System.Drawing.Size(530,300)
    $form.StartPosition = 'CenterScreen'
    $form.FormBorderStyle = 'FixedDialog'
    $form.MaximizeBox = $false
    $form.MinimizeBox = $false
    $form.Font = New-Object System.Drawing.Font('Segoe UI',10)
    $label = New-Object System.Windows.Forms.Label
    $label.Location = New-Object System.Drawing.Point(18,16)
    $label.Size = New-Object System.Drawing.Size(480,65)
    $label.Text = 'SYSTEM / Highest privileges verified. Changes affect only the existing controller task. No immediate restart, workload admission change or Docker operation.'
    $form.Controls.Add($label)
    $restart = New-Object System.Windows.Forms.CheckBox
    $restart.Location = New-Object System.Drawing.Point(18,88)
    $restart.Size = New-Object System.Drawing.Size(480,28)
    $restart.Text = 'Restart after failure (3 attempts, 1 minute apart)'
    $restart.Checked = $task.Settings.RestartCount -gt 0
    $form.Controls.Add($restart)
    $startup = New-Object System.Windows.Forms.CheckBox
    $startup.Location = New-Object System.Drawing.Point(18,122)
    $startup.Size = New-Object System.Drawing.Size(480,28)
    $startup.Text = 'Start controller at Windows boot'
    $startup.Checked = @($boot | Where-Object Enabled).Count -gt 0
    $form.Controls.Add($startup)
    $note = New-Object System.Windows.Forms.Label
    $note.Location = New-Object System.Drawing.Point(18,158)
    $note.Size = New-Object System.Drawing.Size(480,40)
    $note.Text = 'The existing controller action, security principal and non-boot triggers are preserved.'
    $form.Controls.Add($note)
    $apply = New-Object System.Windows.Forms.Button
    $apply.Text = 'Apply'; $apply.Location = New-Object System.Drawing.Point(300,207); $apply.Size = New-Object System.Drawing.Size(92,32); $apply.DialogResult = 'OK'
    $cancel = New-Object System.Windows.Forms.Button
    $cancel.Text = 'Cancel'; $cancel.Location = New-Object System.Drawing.Point(400,207); $cancel.Size = New-Object System.Drawing.Size(92,32); $cancel.DialogResult = 'Cancel'
    $form.Controls.Add($apply); $form.Controls.Add($cancel); $form.AcceptButton = $apply; $form.CancelButton = $cancel
    if ($form.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) { exit 0 }
    # Reject concurrent edits while the dialog was open.
    if ((Export-ScheduledTask -TaskName $name -TaskPath '\HomeLab\Applications\AWAC\') -cne $original) { throw 'Task changed concurrently. Reopen the dialog.' }
    $svc = New-Object -ComObject 'Schedule.Service'
    $svc.Connect()
    $folder = $svc.GetFolder('\HomeLab\Applications\AWAC')
    $registered = $folder.GetTask($name)
    $definition = $registered.Definition
    $beforeXml = $definition.XmlText
    $beforeSddl = $registered.GetSecurityDescriptor(7)
    $definition.Settings.RestartCount = if ($restart.Checked) {3} else {0}
    if ($restart.Checked) { $definition.Settings.RestartInterval = 'PT1M' }
    $bootCount = 0
    foreach ($trigger in $definition.Triggers) {
        if ($trigger.Type -eq 8) { $trigger.Enabled = $startup.Checked; $bootCount++ }
    }
    if ($startup.Checked -and $bootCount -eq 0) { $trigger = $definition.Triggers.Create(8); $trigger.Enabled = $true }
    # Retain the original XML for administrator-only recovery, in a newly created protected directory.
    $backupRoot = 'C:\ProgramData\HomeLab\AWAC\State'
    $trusted = @('S-1-5-18','S-1-5-32-544','S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464')
    # Native .NET Framework ACL reader avoids Microsoft.PowerShell.Security
    # module resolution while retaining the owner and write-access checks.
    $directory = [IO.DirectoryInfo]::new($backupRoot)
    if (-not $directory.Exists -or ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Missing or unexpected backup root reparse point.' }
    $acl = [IO.Directory]::GetAccessControl($backupRoot, [Security.AccessControl.AccessControlSections]::Owner -bor [Security.AccessControl.AccessControlSections]::Access)
    if ($acl.GetOwner([Security.Principal.SecurityIdentifier]).Value -notin $trusted) { throw 'Untrusted backup root owner.' }
    foreach ($ace in $acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier])) {
        if ($ace.AccessControlType -eq 'Allow' -and $ace.IdentityReference.Value -notin $trusted -and ([int]$ace.FileSystemRights -band 0xD0156)) { throw 'Backup directory has an unexpected write ACL.' }
    }
    $backup = Join-Path $backupRoot ('controller-policy-' + [guid]::NewGuid().ToString('N') + '.xml')
    [IO.File]::WriteAllText($backup,$beforeXml,[Text.Encoding]::Unicode)
    # TASK_UPDATE | TASK_IGNORE_REGISTRATION_TRIGGERS | TASK_DONT_ADD_PRINCIPAL_ACE.
    # No password is passed for the LocalSystem service-account principal.
    try {
        $null = $folder.RegisterTaskDefinition($name,$definition,52,'SYSTEM',$null,5,$beforeSddl)
        $after = $folder.GetTask($name)
        $actual = $after.Definition
        [xml]$oldXml = $beforeXml
        [xml]$newXml = $actual.XmlText
        if ($oldXml.Task.Actions.OuterXml -cne $newXml.Task.Actions.OuterXml -or $oldXml.Task.Principals.OuterXml -cne $newXml.Task.Principals.OuterXml) { throw 'Action or principal readback drift.' }
        if ($after.GetSecurityDescriptor(7) -cne $beforeSddl) { throw 'Task security descriptor drift.' }
        $actualBoot = @($actual.Triggers | Where-Object {$_.Type -eq 8 -and $_.Enabled}).Count -gt 0
        if ($actualBoot -ne $startup.Checked -or $actual.Settings.RestartCount -ne $(if($restart.Checked){3}else{0}) -or ($restart.Checked -and $actual.Settings.RestartInterval -ne 'PT1M')) { throw 'Policy readback mismatch.' }
    } catch {
        $why = $_.Exception.Message
        try { $restore = $svc.NewTask(0); $restore.XmlText = $beforeXml; $null = $folder.RegisterTaskDefinition($name,$restore,52,'SYSTEM',$null,5,$beforeSddl) } catch { throw "Policy update failed: $why. Rollback failed: $($_.Exception.Message). Backup: $backup" }
        throw "Policy update failed and rollback was requested: $why. Backup: $backup"
    }
    Message "Policy applied and verified. SYSTEM / Highest retained. Backup: $backup"
    exit 0
} catch { Message $_.Exception.Message; exit 1 }
