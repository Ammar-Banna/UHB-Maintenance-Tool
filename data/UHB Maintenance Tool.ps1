# Check for admin privileges and elevate if necessary
If (-NOT ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole] "Administrator"))
{
    Start-Process powershell.exe "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`"" -Verb RunAs
    exit
}

# Load required assemblies
Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$wshell = New-Object -ComObject wscript.shell
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class Win32 {
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wp, IntPtr lp);
}
"@ -Language CSharp

# Define paths
$script:functionsPath = "$PSScriptRoot\Functions.ps1"
$script:setupFilesPath = "$PSScriptRoot\setupFiles"
$script:passwordPath = "$PSScriptRoot\password.txt"

# Create setupFiles directory if it doesn't exist
if (-not (Test-Path -Path $script:setupFilesPath)) {
    New-Item -ItemType Directory -Path $script:setupFilesPath | Out-Null
}

# Function to save encrypted password to file
function Save-EncryptedPassword {
    param([string]$Password)
    try {
        $securePassword = ConvertTo-SecureString -String $Password -AsPlainText -Force
        $encryptedPassword = ConvertFrom-SecureString -SecureString $securePassword
        Set-Content -Path $script:passwordPath -Value $encryptedPassword -Force
    }
    catch {
        [System.Windows.Forms.MessageBox]::Show("Failed to save encrypted password: $_", "Error")
    }
}

# Function to load encrypted password from file
function Get-EncryptedPassword {
    try {
        if (Test-Path -Path $script:passwordPath) {
            $encryptedPassword = Get-Content -Path $script:passwordPath
            $securePassword = ConvertTo-SecureString -String $encryptedPassword
            $bstr = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePassword)
            return [System.Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr)
        }
        else {
            # If no password file exists, initialize with default password
            Save-EncryptedPassword -Password "000000"
            return "000000"
        }
    }
    catch {
        [System.Windows.Forms.MessageBox]::Show("Failed to load encrypted password: $_", "Error")
        return $null
    }
}

function kill-process {
    $psPID = $PID
    $wt = Get-Process -Name WindowsTerminal -ErrorAction SilentlyContinue
    if ($wt) { $wtPID = $wt.Id }
    Get-Process | Where-Object {
        $_.MainWindowTitle -ne "" -and
        $_.Id -ne $psPID -and
        ($null -eq $wtPID -or $_.Id -ne $wtPID)
    } | Stop-Process -Force
}

function find-Window {
    param(
        [string]$WindowTitle
    )
    do {
        Start-Sleep -Seconds 1
        $windowFound = Get-Process | Where-Object {
            $_.MainWindowTitle -like "*$windowTitle*"
        }
    } while (-not $windowFound)
}

if (Test-Path -Path $script:functionsPath) {
    . $script:functionsPath
}

function Get-ExternalFunctions {
    if (Test-Path -Path $script:functionsPath) {
        try {
            $functionContent = Get-Content -Path $script:functionsPath -Raw
            $functionNames = [regex]::Matches($functionContent, 'function\s+([\w-]+)\s*\{') | 
                ForEach-Object { $_.Groups[1].Value }
            return $functionNames
        }
        catch {
            Write-Warning "Failed to load functions: $_"
        }
    }
    return @()
}

function Get-PredefinedPrograms {
    $result = @{}
    
    if (Test-Path -Path $script:functionsPath) {
        try {
            . $script:functionsPath
            if ($null -ne $predefinedPrograms -and $predefinedPrograms.Count -gt 0) {
                $result = $predefinedPrograms
            }
        }
        catch {
            Write-Warning "Failed to load predefined programs: $_"
        }
    }
    
    return $result
}

function Move-ExecutableToCentral {
    param([string]$sourcePath)
    
    $fileName = [System.IO.Path]::GetFileName($sourcePath)
    $destPath = Join-Path $script:setupFilesPath $fileName
    
    if ($sourcePath -eq $destPath -or (Test-Path -Path $destPath)) {
        $destPath = "setupFiles\$fileName"
        return $destPath
    }
    
    try {
        Copy-Item -Path $sourcePath -Destination $destPath -Force -ErrorAction Stop
        $destPath = "setupFiles\$fileName"
        return $destPath
    }
    catch {
        [System.Windows.Forms.MessageBox]::Show("Failed to move file: $_", "Error")
        if ($sourcePath -match 'AppData\\.*') {
            $sourcePath = $sourcePath.Substring($sourcePath.IndexOf('AppData'))
        }
        return $sourcePath
    }
}

class InstalledProgram {
    [string]$Name
    [string]$Type = "Program"
    [string]$FilePath
    [string]$SilentSwitch
    [string]$VerificationPath
    [string]$FunctionName
}

class ProgramGroup {
    [string]$GroupName
    [System.Collections.Generic.List[InstalledProgram]]$Programs = [System.Collections.Generic.List[InstalledProgram]]::new()
}

$script:savePath = Join-Path $PSScriptRoot "UHB_Maintenance_Data.xml"

$form = New-Object System.Windows.Forms.Form
$form.Text = "UHB Maintenance Tool"
$form.Width = 800
$form.Height = 600
$form.StartPosition = 'CenterScreen'
$form.FormBorderStyle = 'None'
$icon_path = Join-Path $PSScriptRoot "ico\tool_icon.ico"
$form.icon = [System.Drawing.Icon]::ExtractAssociatedIcon($icon_path)
$background_image_path = Join-Path $PSScriptRoot "ico\form_background.png"
$form.BackgroundImage = [system.drawing.image]::FromFile($background_image_path)
$form.BackgroundImageLayout = "Stretch"
$form.KeyPreview = $true
$script:programs_panel = $null
$script:currentGroup = $null

$script:drag_handler = {
    [Win32]::ReleaseCapture() | Out-Null
    $form = $this.FindForm()
    [Win32]::SendMessage($form.Handle, 0xA1, 2, 0) | Out-Null
}

$global:ProgramGroups = @{}
$global:IsAdmin = $false

$close_button = New-Object System.Windows.Forms.Button
$close_button.Text = "X"
$close_button.Size = New-Object System.Drawing.Size(25, 25)
$close_button.FlatStyle = 'Flat'
$close_button.FlatAppearance.BorderSize = 0
$close_button.BackColor = 'Transparent'
$close_button.ForeColor = 'White'
$close_button.Font = New-Object System.Drawing.Font("Gill Sans MT", 13)
$close_button.Top = 5
$close_button.Left = $form.Width - $close_button.Width - 5
$close_button.Add_Click({ $form.Close() })
$form.Controls.Add($close_button)

$minimize_button = New-Object System.Windows.Forms.Button
$minimize_button.Text = "-"
$minimize_button.Size = New-Object System.Drawing.Size(25, 25)
$minimize_button.FlatStyle = 'Flat'
$minimize_button.FlatAppearance.BorderSize = 0
$minimize_button.BackColor = 'Transparent'
$minimize_button.ForeColor = 'White'
$minimize_button.Font = New-Object System.Drawing.Font("Segoe UI", 25)
$minimize_button.Top = 5
$minimize_button.Left = $form.Width - $close_button.Width - $minimize_button.Width - 10
$minimize_button.Add_Click({ $form.WindowState = 'Minimized' })
$form.Controls.Add($minimize_button)

$uhb_logo = New-Object System.Windows.Forms.PictureBox
$uhb_logo.ImageLocation = Join-Path $PSScriptRoot "ico\UHB_logo.png"
$uhb_logo.Width = 270
$uhb_logo.Height = 75
$uhb_logo.Top = 10
$uhb_logo.Left = ($form.Width / 2) - ($uhb_logo.Width / 2)
$uhb_logo.BackColor = 'Transparent'
$uhb_logo.SizeMode = 'StretchImage'
$uhb_logo.Add_MouseDown($script:drag_handler)
$form.Controls.Add($uhb_logo)

$form_title = New-Object System.Windows.Forms.Label
$form_title.Text = "UHB Maintenance Tool"
$form_title.BackColor = 'Transparent'
$form_title.Font = New-Object System.Drawing.Font("Segoe UI", 16)
$form_title.ForeColor = '#8c321e'
$form_title.Width = $form_title.Text.Length*12
$form_title.TextAlign = 'MiddleCenter'
$form_title.Height = 30
$form_title.Top = $uhb_logo.Height + 20
$form_title.Left = ($form.Width/2) - ($form_title.Width/2)
$form_title.Add_MouseDown($script:drag_handler)
$form.Controls.Add($form_title)

$home_panel = New-Object System.Windows.Forms.Panel
$home_panel.Dock = 'Fill'
$home_panel.BackColor = 'Transparent'
$form.Controls.Add($home_panel)

$admin_button = New-Object System.Windows.Forms.Button
$admin_button.Text = "Administrator Login"
$admin_button.Size = New-Object System.Drawing.Size(150, 40)
$admin_button.Top = 20
$admin_button.Left = 20
$admin_button.BackColor = '#8c321e'
$admin_button.Font = New-Object System.Drawing.Font("Segoe UI", 8, [System.Drawing.FontStyle]::Bold)
$admin_button.ForeColor = 'White'
$admin_button.FlatStyle = 'Flat'
$admin_button.FlatAppearance.BorderSize = 0
$admin_button.Add_Click({
    Show-LoginForm
})
$home_panel.Controls.Add($admin_button)
$global:admin_button_home = $admin_button

$task_panel = New-Object System.Windows.Forms.Panel
$task_panel.Dock = 'Fill'
$task_panel.BackColor = 'Transparent'
$task_panel.Visible = $false
$form.Controls.Add($task_panel)

$groups_panel = New-Object System.Windows.Forms.FlowLayoutPanel
$groups_panel.Height = 330
$groups_panel.Width = 248
$groups_panel.Top = ($form.Height / 2) - ($groups_panel.Height / 3)
$groups_panel.Left = ($form.Width / 2) - ($groups_panel.Width / 2)
$groups_panel.AutoScroll = $true
$home_panel.Controls.Add($groups_panel)

$groups_panel_label = New-Object System.Windows.Forms.Label
$groups_panel_label.Text = "Select Group of Tasks"
$groups_panel_label.BackColor = 'Transparent'
$groups_panel_label.Font = New-Object System.Drawing.Font("Segoe UI", 14)
$groups_panel_label.Width = $groups_panel_label.Text.Length*12
$groups_panel_label.Height = 30
$groups_panel_label.TextAlign = 'MiddleCenter'
$groups_panel_label.Left = ($form.Width / 2) - ($groups_panel_label.Width / 2)
$groups_panel_label.Top = $groups_panel.Top - 40
$groups_panel_label.ForeColor = '#8c321e'
$home_panel.Controls.Add($groups_panel_label)

function Update-GroupsPanel {
    if ($groups_panel.Controls.Count -gt 5) {
        $groups_panel.Width = 512
        $groups_panel.Left = ($form.Width / 2) - ($groups_panel.Width / 2) + 8.5
    }
    else {
        $groups_panel.Width = 248
        $groups_panel.Left = ($form.Width / 2) - ($groups_panel.Width / 2)
    }
}

$add_group_button = New-Object System.Windows.Forms.Button
$add_group_button.Text = "+"
$add_group_button.Width = 240
$add_group_button.Height = 60
$add_group_button.BackColor = '#8c321e'
$add_group_button.ForeColor = 'White'
$add_group_button.Font = New-Object System.Drawing.Font("Segoe UI", 30)
$add_group_button.FlatStyle = 'Flat'
$add_group_button.FlatAppearance.BorderSize = 0
$add_group_button.Visible = $false 
$groups_panel.Controls.Add($add_group_button)

$change_password_button = New-Object System.Windows.Forms.Button
$change_password_button.Text = "Change Password"
$change_password_button.Size = New-Object System.Drawing.Size(150, 40)
$change_password_button.Top = $form.Height - $change_password_button.Height - 20
$change_password_button.Left = 20
$change_password_button.BackColor = '#8c321e'
$change_password_button.Font = New-Object System.Drawing.Font("Segoe UI", 8, [System.Drawing.FontStyle]::Bold)
$change_password_button.ForeColor = 'White'
$change_password_button.FlatStyle = 'Flat'
$change_password_button.FlatAppearance.BorderSize = 0
$change_password_button.Add_Click({
    Show-ChangePasswordForm
})
$change_password_button.Visible = $false
$home_panel.Controls.Add($change_password_button)

$movement_box = New-Object System.Windows.Forms.Panel
$movement_box.Width = $form.Width
$movement_box.Height = $form_title.Bottom
$movement_box.Location = New-Object System.Drawing.Point(0, 0)
$movement_box.Add_MouseDown($script:drag_handler)
$home_panel.Controls.Add($movement_box)

function Update-AdminFeatures {
    $admin_button_text = if ($global:IsAdmin) { "Logout" } else { "Administrator Login" }
    
    if ($global:admin_button_home) {
        $global:admin_button_home.Text = $admin_button_text
    }
    $add_group_button.Visible = $global:IsAdmin
    $change_password_button.Visible = $global:IsAdmin
}

function Show-ChangePasswordForm {
    # Initialize form
    $form = New-Object System.Windows.Forms.Form
    $form.Text = "Change Password"
    $form.FormBorderStyle = 'None'
    $form.Size = New-Object System.Drawing.Size(300, 280)
    $form.StartPosition = "CenterParent"
    $form.MaximizeBox = $false
    $form.BackColor = '#550000'
    $form.Font = New-Object System.Drawing.Font("Segoe UI", 10)
    $form.Add_MouseDown($script:drag_handler)

    # Create title label
    $titleLabel = New-Object System.Windows.Forms.Label
    $titleLabel.Text = "Change Password"
    $titleLabel.Size = New-Object System.Drawing.Size(260, 25)
    $titleLabel.Location = New-Object System.Drawing.Point(20, 20)
    $titleLabel.TextAlign = 'MiddleCenter'
    $titleLabel.ForeColor = 'White'
    $form.Controls.Add($titleLabel)

    # Create current password label and textbox
    $currentPasswordLabel = New-Object System.Windows.Forms.Label
    $currentPasswordLabel.Text = "Current Password:"
    $currentPasswordLabel.Size = New-Object System.Drawing.Size(260, 25)
    $currentPasswordLabel.Location = New-Object System.Drawing.Point(20, 60)
    $currentPasswordLabel.TextAlign = 'MiddleLeft'
    $currentPasswordLabel.ForeColor = 'White'
    $form.Controls.Add($currentPasswordLabel)

    $currentPasswordTextbox = New-Object System.Windows.Forms.TextBox
    $currentPasswordTextbox.Size = New-Object System.Drawing.Size(200, 25)
    $currentPasswordTextbox.Location = New-Object System.Drawing.Point(50, 85)
    $currentPasswordTextbox.PasswordChar = '*'
    $form.Controls.Add($currentPasswordTextbox)

    # Create new password label and textbox
    $newPasswordLabel = New-Object System.Windows.Forms.Label
    $newPasswordLabel.Text = "New Password:"
    $newPasswordLabel.Size = New-Object System.Drawing.Size(260, 25)
    $newPasswordLabel.Location = New-Object System.Drawing.Point(20, 120)
    $newPasswordLabel.TextAlign = 'MiddleLeft'
    $newPasswordLabel.ForeColor = 'White'
    $form.Controls.Add($newPasswordLabel)

    $newPasswordTextbox = New-Object System.Windows.Forms.TextBox
    $newPasswordTextbox.Size = New-Object System.Drawing.Size(200, 25)
    $newPasswordTextbox.Location = New-Object System.Drawing.Point(50, 145)
    $newPasswordTextbox.PasswordChar = '*'
    $form.Controls.Add($newPasswordTextbox)

    # Create buttons
    $changePasswordButton = New-Object System.Windows.Forms.Button
    $changePasswordButton.Text = "Change"
    $changePasswordButton.Size = New-Object System.Drawing.Size(100, 30)
    $changePasswordButton.Location = New-Object System.Drawing.Point(50, 200)
    $changePasswordButton.FlatStyle = 'Flat'
    $changePasswordButton.FlatAppearance.BorderSize = 0
    $changePasswordButton.BackColor = '#333333'
    $changePasswordButton.ForeColor = 'White'
    $form.Controls.Add($changePasswordButton)

    $cancelButton = New-Object System.Windows.Forms.Button
    $cancelButton.Text = "Cancel"
    $cancelButton.Size = New-Object System.Drawing.Size(100, 30)
    $cancelButton.Location = New-Object System.Drawing.Point(150, 200)
    $cancelButton.FlatStyle = 'Flat'
    $cancelButton.FlatAppearance.BorderSize = 0
    $cancelButton.BackColor = '#333333'
    $cancelButton.ForeColor = 'White'
    $form.Controls.Add($cancelButton)

    # Event handlers
    $changePasswordButton.Add_Click({
        # Validate inputs
        if ([string]::IsNullOrWhiteSpace($currentPasswordTextbox.Text) -or 
            [string]::IsNullOrWhiteSpace($newPasswordTextbox.Text)) {
            [System.Windows.Forms.MessageBox]::Show(
                "Please fill in both password fields",
                "Input Error",
                [System.Windows.Forms.MessageBoxButtons]::OK,
                [System.Windows.Forms.MessageBoxIcon]::Warning
            )
            return
        }

        # Load current password
        $currentStoredPassword = Get-EncryptedPassword
        if ($null -eq $currentStoredPassword) {
            [System.Windows.Forms.MessageBox]::Show(
                "Failed to load current password",
                "Error",
                [System.Windows.Forms.MessageBoxButtons]::OK,
                [System.Windows.Forms.MessageBoxIcon]::Error
            )
            return
        }

        # Verify current password and update
        if ($currentPasswordTextbox.Text -eq $currentStoredPassword) {
            if ($newPasswordTextbox.Text.Length -lt 6) {
                [System.Windows.Forms.MessageBox]::Show(
                    "New password must be at least 6 characters long",
                    "Invalid Password",
                    [System.Windows.Forms.MessageBoxButtons]::OK,
                    [System.Windows.Forms.MessageBoxIcon]::Warning
                )
                return
            }

            # Save new password
            Save-EncryptedPassword -Password $newPasswordTextbox.Text
            Update-AdminFeatures
            $form.Close()
            [System.Windows.Forms.MessageBox]::Show(
                "Password changed successfully",
                "Success",
                [System.Windows.Forms.MessageBoxButtons]::OK,
                [System.Windows.Forms.MessageBoxIcon]::Information
            )
        } else {
            [System.Windows.Forms.MessageBox]::Show(
                "Incorrect current password",
                "Authentication Failed",
                [System.Windows.Forms.MessageBoxButtons]::OK,
                [System.Windows.Forms.MessageBoxIcon]::Error
            )
            $currentPasswordTextbox.Text = ""
            $currentPasswordTextbox.Focus()
        }
    })

    $cancelButton.Add_Click({
        $form.Close()
    })

    # Set focus on form shown
    $form.Add_Shown({
        $currentPasswordTextbox.Focus()
    })

    # Show the form
    $form.ShowDialog() | Out-Null
}

function Show-LoginForm {
    if ($global:IsAdmin) {
        $global:IsAdmin = $false
        Update-AdminFeatures
        return
    }
    
    $login_form = New-Object System.Windows.Forms.Form
    $login_form.Text = "Administrator Login"
    $login_form.icon = $form.icon
    $login_form.FormBorderStyle = 'None'
    $login_form.Width = 300
    $login_form.Height = 200
    $login_form.StartPosition = "CenterParent"
    $login_form.MaximizeBox = $false
    $login_form.BackColor = '#550000'
    $login_form.Add_MouseDown($script:drag_handler)
    
    $title_label = New-Object System.Windows.Forms.Label
    $title_label.Text = "Administrator Login"
    $title_label.Width = 260
    $title_label.Height = 25
    $title_label.Left = ($login_form.Width / 2) - ($title_label.Width / 2)
    $title_label.Top = 10
    $title_label.Font = New-Object System.Drawing.Font("Segoe UI", 12, [System.Drawing.FontStyle]::Bold)
    $title_label.ForeColor = 'White'
    $title_label.TextAlign = 'MiddleCenter'
    $title_label.Add_MouseDown($script:drag_handler)
    $login_form.Controls.Add($title_label)
    
    $password_textbox = New-Object System.Windows.Forms.TextBox
    $password_textbox.Width = $login_form.Width - 40
    $password_textbox.Left = ($login_form.Width/2) - ($password_textbox.Width/2)
    $password_textbox.Top = ($login_form.Height/2) - $password_textbox.Height
    $password_textbox.PasswordChar = '*'
    $login_form.Controls.Add($password_textbox)
    
    $password_label = New-Object System.Windows.Forms.Label
    $password_label.Text = "Password:"
    $password_label.AutoSize = $true
    $password_label.Left = $password_textbox.Left
    $password_label.Top = $password_textbox.Top - 20
    $password_label.Font = New-Object System.Drawing.Font("Segoe UI", 10, [System.Drawing.FontStyle]::Bold)
    $password_label.ForeColor = 'White'
    $password_label.Add_MouseDown($script:drag_handler)
    $login_form.Controls.Add($password_label)

    $cancel_button = New-Object System.Windows.Forms.Button
    $cancel_button.Text = "Cancel"
    $cancel_button.Width = 100
    $cancel_button.Height = 30
    $cancel_button.Left = $login_form.Width - $cancel_button.Width - 20
    $cancel_button.Top = $login_form.Height - $cancel_button.Height - 20
    $cancel_button.BackColor = 'White'
    $cancel_button.FlatStyle = 'Flat'
    $cancel_button.FlatAppearance.BorderColor = 'White'
    $cancel_button.DialogResult = 'Cancel'
    $login_form.Controls.Add($cancel_button)

    $login_button = New-Object System.Windows.Forms.Button
    $login_button.Text = "Login"
    $login_button.Width = 100
    $login_button.Height = 30
    $login_button.Left = $cancel_button.Left - $login_button.Width - 10
    $login_button.Top = $login_form.Height - $login_button.Height - 20
    $login_button.BackColor = 'White'
    $login_button.FlatStyle = 'Flat'
    $login_button.FlatAppearance.BorderColor = 'White'
    $login_button.DialogResult = 'None'
    $login_button.Add_Click({
        $storedPassword = Get-EncryptedPassword
        if ($null -eq $storedPassword) {
            [System.Windows.Forms.MessageBox]::Show("Failed to load password", "Error")
            return
        }
        if ($password_textbox.Text -eq $storedPassword) {
            $global:IsAdmin = $true
            $login_form.DialogResult = [System.Windows.Forms.DialogResult]::OK
        } else {
            [System.Windows.Forms.MessageBox]::Show("Incorrect password", "Login Failed")
        }
    })
    $login_form.Controls.Add($login_button)

    $login_form.AcceptButton = $login_button
    $login_form.CancelButton = $cancel_button
    
    if ($login_form.ShowDialog($form) -eq [System.Windows.Forms.DialogResult]::OK) {
        Update-AdminFeatures
    }
}

function Create-GroupButton {
    param([ProgramGroup]$group)
    
    $existingButton = $null
    foreach ($control in $groups_panel.Controls) {
        if ($control -is [System.Windows.Forms.Button] -and $control.Tag -eq $group.GroupName) {
            $existingButton = $control
            break
        }
    }

    if ($null -ne $existingButton) {
        return $existingButton
    }
    
    $new_group_button = New-Object System.Windows.Forms.Button
    $new_group_button.Size = New-Object System.Drawing.Size(240, 60)
    $new_group_button.Text = $group.GroupName
    $new_group_button.BackColor = '#8c321e'
    $new_group_button.ForeColor = 'White'
    $new_group_button.Font = New-Object System.Drawing.Font("Segoe UI", 15, [System.Drawing.FontStyle]::Bold)
    $new_group_button.FlatStyle = 'Flat'
    $new_group_button.FlatAppearance.BorderSize = 0
    $new_group_button.Tag = $group.GroupName
    $new_group_button.Add_Click({
        Show-InstallationPanel -group_name $this.Tag
    })
    
    $new_group_button.Add_MouseDown({
        if ($_.Button -eq [System.Windows.Forms.MouseButtons]::Right -and $global:IsAdmin) {
            $menu = New-Object System.Windows.Forms.ContextMenuStrip
            
            $editItem = $menu.Items.Add("Edit Group Name")
            $editItem.Tag = $this.Tag
            $editItem.Add_Click({
                $group = $global:ProgramGroups[$this.Tag]
                Show-GroupForm -mode "Edit" -groupToEdit $group
            })
            
            $deleteItem = $menu.Items.Add("Delete Group")
            $deleteItem.Tag = $this.Tag
            $deleteItem.Add_Click({
                Delete-Group -group_name $this.Tag
            })
            
            $menu.Show($this, $_.Location)
        }
    })

    $groups_panel.Controls.Remove($add_group_button)
    $groups_panel.Controls.Add($new_group_button)
    $groups_panel.Controls.Add($add_group_button)
    
    Update-GroupsPanel

    return $new_group_button
}

function Delete-Group {
    param([string]$group_name)
    
    $result = [System.Windows.Forms.MessageBox]::Show(
        "Are you sure you want to delete group '$group_name' and all its programs?", 
        "Confirm Delete", 
        [System.Windows.Forms.MessageBoxButtons]::YesNo, 
        [System.Windows.Forms.MessageBoxIcon]::Warning
    )
    
    if ($result -eq [System.Windows.Forms.DialogResult]::Yes) {
        $global:ProgramGroups.Remove($group_name)
        
        $buttonToRemove = $null
        foreach ($control in $groups_panel.Controls) {
            if ($control -is [System.Windows.Forms.Button] -and $control.Tag -eq $group_name) {
                $buttonToRemove = $control
                break
            }
        }
        
        if ($null -ne $buttonToRemove) {
            $groups_panel.Controls.Remove($buttonToRemove)
            Update-GroupsPanel
        }
    }
}

function Load-SavedData {
    if (Test-Path -Path $script:savePath) {
        try {
            $groups_panel.Controls.Clear()
            $groups_panel.Controls.Add($add_group_button)
            
            $loadedGroups = Import-Clixml -Path $script:savePath
            $global:ProgramGroups = [System.Collections.Specialized.OrderedDictionary]::new()
            
            foreach ($deserializedGroup in $loadedGroups) {
                $newGroup = [ProgramGroup]::new()
                $newGroup.GroupName = $deserializedGroup.GroupName
                
                foreach ($deserializedProgram in $deserializedGroup.Programs) {
                    $newProgram = [InstalledProgram]::new()
                    $newProgram.Name = $deserializedProgram.Name
                    $newProgram.Type = if ($deserializedProgram.Type) { $deserializedProgram.Type } else { "Program" }
                    $newProgram.FilePath = $deserializedProgram.FilePath
                    $newProgram.SilentSwitch = $deserializedProgram.SilentSwitch
                    $newProgram.VerificationPath = $deserializedProgram.VerificationPath
                    $newProgram.FunctionName = $deserializedProgram.FunctionName
                    $newGroup.Programs.Add($newProgram)
                }
                
                $global:ProgramGroups[$newGroup.GroupName] = $newGroup
                Create-GroupButton -group $newGroup
            }
        }
        catch {
            [System.Windows.Forms.MessageBox]::Show("Failed to load saved data: $_", "Error")
        }
    }
}

$add_group_button.Add_Click({
    Show-GroupForm -mode "Add"
})

function Show-GroupForm {
    param(
        [string]$mode = "Add",
        [ProgramGroup]$groupToEdit = $null
    )
    
    $formTitle = if ($mode -eq "Add") { "Add New Group" } else { "Edit Group Name" }
    $admin_button_text = if ($mode -eq "Add") { "Add" } else { "Save" }
    
    $group_form = New-Object System.Windows.Forms.Form
    $group_form.Text = $formTitle
    $group_form.icon = $form.icon
    $group_form.FormBorderStyle = 'None'
    $group_form.Width = 300
    $group_form.Height = 170
    $group_form.StartPosition = "CenterParent"
    $group_form.MaximizeBox = $false
    $group_form.BackColor = '#550000'
    $group_form.Font = New-Object System.Drawing.Font("Segoe UI", 10)
    $group_form.Add_MouseDown($script:drag_handler)
    
    $title_label = New-Object System.Windows.Forms.Label
    $title_label.Text = $formTitle
    $title_label.Width = 260
    $title_label.Height = 25
    $title_label.Left = ($group_form.Width / 2) - ($title_label.Width / 2)
    $title_label.Top = 10
    $title_label.Font = New-Object System.Drawing.Font("Segoe UI", 12, [System.Drawing.FontStyle]::Bold)
    $title_label.ForeColor = 'White'
    $title_label.TextAlign = 'MiddleCenter'
    $title_label.Add_MouseDown($script:drag_handler)
    $group_form.Controls.Add($title_label)
    
    $group_name_textbox = New-Object System.Windows.Forms.TextBox
    $group_name_textbox.Width = $group_form.Width - 40
    $group_name_textbox.Left = ($group_form.Width/2) - ($group_name_textbox.Width/2)
    $group_name_textbox.Top = ($group_form.Height/2) - $group_name_textbox.Height
    
    if ($mode -eq "Edit" -and $groupToEdit) {
        $group_name_textbox.Text = $groupToEdit.GroupName
    }
    
    $group_form.Controls.Add($group_name_textbox)

    $group_name_label = New-Object System.Windows.Forms.Label
    $group_name_label.Left = $group_name_textbox.Left 
    $group_name_label.Top = $group_name_textbox.Top - 20
    $group_name_label.Size = New-Object System.Drawing.Size(200, 20)
    $group_name_label.Text = "Group Name:"
    $group_name_label.Font = New-Object System.Drawing.Font("Segoe UI", 10, [System.Drawing.FontStyle]::Bold)
    $group_name_label.ForeColor = 'White'
    $group_name_label.Add_MouseDown($script:drag_handler)  
    $group_form.Controls.Add($group_name_label)
    
    $cancel_button = New-Object System.Windows.Forms.Button
    $cancel_button.Text = "Cancel"
    $cancel_button.Width = 80
    $cancel_button.Height = 30
    $cancel_button.Left = $group_form.Width - $cancel_button.Width - 20
    $cancel_button.Top = $group_form.Height - $cancel_button.Height - 20
    $cancel_button.BackColor = 'White'
    $cancel_button.FlatStyle = 'Flat'
    $cancel_button.FlatAppearance.BorderColor = 'White'
    $cancel_button.DialogResult = 'Cancel'
    $group_form.Controls.Add($cancel_button)
    
    $ok_button = New-Object System.Windows.Forms.Button
    $ok_button.Text = $admin_button_text
    $ok_button.Width = 80
    $ok_button.Height = 30
    $ok_button.Left = $cancel_button.Left - $ok_button.Width - 10
    $ok_button.Top = $group_form.Height - $ok_button.Height - 20
    $ok_button.BackColor = 'White'
    $ok_button.FlatStyle = 'Flat'
    $ok_button.FlatAppearance.BorderColor = 'White'
    $ok_button.DialogResult = 'OK'
    $group_form.Controls.Add($ok_button)

    $group_form.AcceptButton = $ok_button
    $group_form.CancelButton = $cancel_button
    
    if ($group_form.ShowDialog($form) -eq [System.Windows.Forms.DialogResult]::OK) {
        $group_name = $group_name_textbox.Text.Trim()
        if (-not [string]::IsNullOrEmpty($group_name)) {
            if ($mode -eq "Add") {
                if ($global:ProgramGroups.Contains($group_name)) {
                    [System.Windows.Forms.MessageBox]::Show("Group name '$group_name' already exists!", "Error")
                    return
                }
                
                $new_group = [ProgramGroup]::new()
                $new_group.GroupName = $group_name
                $global:ProgramGroups[$group_name] = $new_group
                Create-GroupButton -group $new_group
            }
            elseif ($mode -eq "Edit" -and $groupToEdit) {
                $oldName = $groupToEdit.GroupName
                if ($group_name -ne $oldName) {
                    if ($global:ProgramGroups.Contains($group_name)) {
                        [System.Windows.Forms.MessageBox]::Show("Group name '$group_name' already exists!", "Error")
                        return
                    }
                    
                    $newOrderedDictionary = [System.Collections.Specialized.OrderedDictionary]::new()
                    
                    foreach ($key in $global:ProgramGroups.Keys) {
                        if ($key -eq $oldName) {
                            $groupToEdit.GroupName = $group_name
                            $newOrderedDictionary[$group_name] = $groupToEdit
                        } else {
                            $newOrderedDictionary[$key] = $global:ProgramGroups[$key]
                        }
                    }
                    
                    $global:ProgramGroups = $newOrderedDictionary
                    
                    foreach ($control in $groups_panel.Controls) {
                        if ($control -is [System.Windows.Forms.Button] -and $control.Tag -eq $oldName) {
                            $control.Text = $group_name
                            $control.Tag = $group_name
                            break
                        }
                    }
                }
            }
        }
    }
}

function Create-ProgramCard {
    param([InstalledProgram]$program)
    
    $task_button = New-Object System.Windows.Forms.Button
    $task_button.Width = $programs_panel.Width/4.24
    $task_button.Height = 40
    $task_button.Text = $program.Name
    $task_button.Font = New-Object System.Drawing.Font("Segoe UI", 12)
    $task_button.FlatStyle = 'Flat'
    $task_button.FlatAppearance.BorderColor = 'white'
    $task_button.BackColor = '#f1c68e'
    $task_button.ForeColor = 'Black'
    $task_button.TextAlign = 'MiddleCenter'
    $task_button.Cursor = 'Hand'
    $task_button.Tag = @{
        Selected = $false
        Program = $program
    }
    
    $task_button.Add_Click({
        $button_tag = $this.Tag
        $is_selected = $button_tag.Selected
        
        if (-not $is_selected) {
            $this.BackColor = '#8c321e'  
            $this.ForeColor = 'White'
            $this.Font = New-Object System.Drawing.Font("Segoe UI", 12, [System.Drawing.FontStyle]::Bold)
            $button_tag.Selected = $true
        } else {
            $this.BackColor = '#f1c68e'  
            $this.ForeColor = 'Black'
            $this.Font = New-Object System.Drawing.Font("Segoe UI", 12)
            $button_tag.Selected = $false
        }
    })
    
    if ($global:IsAdmin) {
        $program_menu = New-Object System.Windows.Forms.ContextMenuStrip
        
        $edit_item = $program_menu.Items.Add("Edit Program")
        $edit_item.Tag = @{
            Program = $program
            Button = $task_button
        }
        $edit_item.Add_Click({
            $data = $this.Tag
            $program_to_edit = $data.Program
            $result = Show-ProgramForm -mode "Edit" -group_name $script:currentGroup -programToEdit $program_to_edit
            if ($result) {
                $group = $global:ProgramGroups[$script:currentGroup]
                Update-ProgramsPanel -group $group
            }
        })
        
        $delete_item = $program_menu.Items.Add("Delete Program")
        $delete_item.Tag = @{
            Program = $program
            Button = $task_button
        }
        $delete_item.Add_Click({
            $data = $this.Tag
            $program_to_delete = $data.Program
            $button_to_remove = $data.Button
            
            $result = [System.Windows.Forms.MessageBox]::Show(
                "Are you sure you want to delete program '$($program_to_delete.Name)'?", 
                "Confirm Delete", 
                [System.Windows.Forms.MessageBoxButtons]::YesNo, 
                [System.Windows.Forms.MessageBoxIcon]::Warning
            )
            
            if ($result -eq [System.Windows.Forms.DialogResult]::Yes) {
                $group = $global:ProgramGroups[$script:currentGroup]
                $group.Programs.Remove($program_to_delete)
                Update-ProgramsPanel -group $group
            }
        })
        
        $program_menu.Items.Add("-") | Out-Null 
        
        $moveBackwardItem = $program_menu.Items.Add("Move Backward")
        $moveBackwardItem.Tag = @{
            Program = $program
            Button = $task_button
        }
        $moveBackwardItem.Add_Click({
            $data = $this.Tag
            $program_to_move = $data.Program
            Move-Program -program $program_to_move -direction 'backward' -group_name $script:currentGroup
        })
        
        $moveForwardItem = $program_menu.Items.Add("Move Forward")
        $moveForwardItem.Tag = @{
            Program = $program
            Button = $task_button
        }
        $moveForwardItem.Add_Click({
            $data = $this.Tag
            $program_to_move = $data.Program
            Move-Program -program $program_to_move -direction 'forward' -group_name $script:currentGroup
        })
        
        $task_button.ContextMenuStrip = $program_menu
    }
    
    return $task_button
}

function Move-Program {
    param(
        [InstalledProgram]$program,
        [string]$direction,
        [string]$group_name
    )
    
    $group = $global:ProgramGroups[$group_name]
    $index = $group.Programs.IndexOf($program)
    
    if ($direction -eq 'forward' -and $index -lt ($group.Programs.Count - 1)) {
        $next_index = $index + 1
        $next_program = $group.Programs[$next_index]
        $group.Programs[$index] = $next_program
        $group.Programs[$next_index] = $program
    }
    elseif ($direction -eq 'backward' -and $index -gt 0) {
        $prev_index = $index - 1
        $prev_program = $group.Programs[$prev_index]
        $group.Programs[$index] = $prev_program
        $group.Programs[$prev_index] = $program
    }
    
    Update-ProgramsPanel -group $group
}

function Update-ProgramsPanel {
    param([ProgramGroup]$group)
    
    $script:programs_panel.Controls.Clear()
    
    foreach ($program in $group.Programs) {
        $program_card = Create-ProgramCard -program $program
        $script:programs_panel.Controls.Add($program_card)
    }
    
    $addButton = New-Object System.Windows.Forms.Button
    $addButton.Width = $script:programs_panel.Width / 4.24
    $addButton.Height = 40
    $addButton.Text = "+"
    $addButton.BackColor = '#f1c68e'
    $addButton.ForeColor = 'Black'
    $addButton.FlatStyle = 'Flat'
    $addButton.FlatAppearance.BorderColor = 'white'
    $addButton.Font = New-Object System.Drawing.Font("Arial", 25)
    $addButton.Tag = $script:currentGroup
    $addButton.Visible = $global:IsAdmin
    $addButton.Add_Click({
        $result = Show-ProgramForm -mode "Add" -group_name $this.Tag
        if ($result) {
            $group = $global:ProgramGroups[$script:currentGroup]
            Update-ProgramsPanel -group $group
        }
    })
    $script:programs_panel.Controls.Add($addButton)
}

function Show-ProgramForm {
    param(
        [string]$mode = "Add",
        [string]$group_name,
        [InstalledProgram]$programToEdit = $null
    )
    
    $formTitle = if ($mode -eq "Add") { "Add New Task" } else { "Edit Task" }
    $admin_button_text = if ($mode -eq "Add") { "Add" } else { "Save" }
    
    $group = $global:ProgramGroups[$group_name]
    $predefinedPrograms = Get-PredefinedPrograms
    
    $program_form = New-Object System.Windows.Forms.Form
    $program_form.Text = $formTitle
    $program_form.icon = $form.icon
    $program_form.FormBorderStyle = 'None'
    $program_form.BackColor = '#550000'
    $program_form.Width = 500
    $program_form.Height = 400
    $program_form.Font = New-Object System.Drawing.Font("Segoe UI", 10)
    $program_form.StartPosition = "CenterParent"
    $program_form.MaximizeBox = $false
    $program_form.Add_MouseDown($script:drag_handler)
    
    $title_label = New-Object System.Windows.Forms.Label
    $title_label.Text = $formTitle
    $title_label.Width = 460
    $title_label.Height = 25
    $title_label.Left = ($program_form.Width / 2) - ($title_label.Width / 2)
    $title_label.Top = 10
    $title_label.Font = New-Object System.Drawing.Font("Segoe UI", 12, [System.Drawing.FontStyle]::Bold)
    $title_label.ForeColor = 'White'
    $title_label.TextAlign = 'MiddleCenter'
    $title_label.Add_MouseDown($script:drag_handler)
    $program_form.Controls.Add($title_label)

    $type_combo = New-Object System.Windows.Forms.ComboBox
    $type_combo.Width = $program_form.Width - 40
    $type_combo.Height = 30
    $type_combo.Left = $program_form.Width/2 - $type_combo.Width/2
    $type_combo.Top = ($program_form.Height * 1.2) / 7
    $type_combo.DropDownStyle = [System.Windows.Forms.ComboBoxStyle]::DropDownList
    $program_form.Controls.Add($type_combo)

    $type_combo.Items.Add("-Standard Program-") | Out-Null
    
    if ($predefinedPrograms.Count -gt 0) {
        $predefinedPrograms.Keys | Sort-Object | ForEach-Object {
            $type_combo.Items.Add($_) | Out-Null
        }
    }

    $type_label = New-Object System.Windows.Forms.Label
    $type_label.Text = "Task Type:"
    $type_label.AutoSize = $true
    $type_label.Left = $type_combo.Left
    $type_label.Top = $type_combo.Top - 20
    $type_label.Font = New-Object System.Drawing.Font("Segoe UI", 10, [System.Drawing.FontStyle]::Bold)
    $type_label.ForeColor = 'White'
    $type_label.Add_MouseDown($script:drag_handler)
    $program_form.Controls.Add($type_label)

    $name_textbox = New-Object System.Windows.Forms.TextBox
    $name_textbox.Width = $program_form.Width - 40
    $name_textbox.Height = 30
    $name_textbox.Left = $program_form.Width/2 - $name_textbox.Width/2
    $name_textbox.Top = ($program_form.Height * 2.2) / 7
    $program_form.Controls.Add($name_textbox)
        
    $name_label = New-Object System.Windows.Forms.Label
    $name_label.Text = "Task Name:"
    $name_label.AutoSize = $true
    $name_label.Left = $name_textbox.Left
    $name_label.Top = $name_textbox.Top - 20
    $name_label.Font = New-Object System.Drawing.Font("Segoe UI", 10, [System.Drawing.FontStyle]::Bold)
    $name_label.ForeColor = 'White'
    $name_label.Add_MouseDown($script:drag_handler)
    $program_form.Controls.Add($name_label)
    
    $path_textbox = New-Object System.Windows.Forms.TextBox
    $path_textbox.Width = $program_form.Width - 105
    $path_textbox.Height = 30
    $path_textbox.Left = 20
    $path_textbox.Top = ($program_form.Height * 3.2) / 7
    $program_form.Controls.Add($path_textbox)
    
    $path_label = New-Object System.Windows.Forms.Label
    $path_label.Text = "Installation File"
    $path_label.AutoSize = $true
    $path_label.Left = $path_textbox.Left
    $path_label.Top = $path_textbox.Top - 20
    $path_label.Font = New-Object System.Drawing.Font("Segoe UI", 10, [System.Drawing.FontStyle]::Bold)
    $path_label.ForeColor = 'White'
    $path_label.Add_MouseDown($script:drag_handler)
    $program_form.Controls.Add($path_label)
    
    $browse_button = New-Object System.Windows.Forms.Button
    $browse_button.Text = "..."
    $browse_button.Width = 60
    $browse_button.Height = 25
    $browse_button.Left = $path_textbox.Right + 5
    $browse_button.Top = $path_textbox.Top
    $browse_button.ForeColor = 'Black'
    $browse_button.BackColor = 'White'
    $browse_button.FlatStyle = 'Flat'
    $browse_button.FlatAppearance.BorderSize = 0
    $browse_button.FlatAppearance.BorderColor = 'White'
    $browse_button.Add_Click({
        $file_dialog = New-Object System.Windows.Forms.OpenFileDialog
        $file_dialog.Filter = "Setup files (*.exe;*.msi)|*.exe;*.msi"
        $file_dialog.Title = "Select Installation File"
        $file_dialog.icon = $form.icon
        if ($file_dialog.ShowDialog() -eq "OK") {
            $path_textbox.Text = $file_dialog.FileName
        }
    })
    $program_form.Controls.Add($browse_button)
        
    $switch_textbox = New-Object System.Windows.Forms.TextBox
    $switch_textbox.Width = $program_form.Width - 40
    $switch_textbox.Height = 30
    $switch_textbox.Left = $program_form.Width/2 - $switch_textbox.Width/2
    $switch_textbox.Top = ($program_form.Height * 4.2) / 7
    $switch_textbox.Text = "/S /v`"/qn`""
    $program_form.Controls.Add($switch_textbox)
    
    $switch_label = New-Object System.Windows.Forms.Label
    $switch_label.Text = "Silent Install Switch:"
    $switch_label.Left = $switch_textbox.Left
    $switch_label.Top = $switch_textbox.Top - 20
    $switch_label.Font = New-Object System.Drawing.Font("Segoe UI", 10, [System.Drawing.FontStyle]::Bold)
    $switch_label.ForeColor = 'White'
    $switch_label.AutoSize = $true
    $program_form.Controls.Add($switch_label)

    $verify_textbox = New-Object System.Windows.Forms.TextBox
    $verify_textbox.Width = $program_form.Width - 40
    $verify_textbox.Height = 30
    $verify_textbox.Left = $program_form.Width/2 - $verify_textbox.Width/2
    $verify_textbox.Top = ($program_form.Height * 5.2) / 7
    $program_form.Controls.Add($verify_textbox)
    
    $verify_label = New-Object System.Windows.Forms.Label
    $verify_label.Text = "Verification Path (after installation):"
    $verify_label.AutoSize = $true
    $verify_label.Left = $verify_textbox.Left
    $verify_label.Top = $verify_textbox.Top - 20
    $verify_label.Font = New-Object System.Drawing.Font("Segoe UI", 10, [System.Drawing.FontStyle]::Bold)
    $verify_label.ForeColor = 'White'
    $verify_label.Add_MouseDown($script:drag_handler)
    $program_form.Controls.Add($verify_label)
        
    $cancel_button = New-Object System.Windows.Forms.Button
    $cancel_button.Text = "Cancel"
    $cancel_button.Width = 100
    $cancel_button.Height = 30
    $cancel_button.Left = $program_form.Width - $cancel_button.Width - 20
    $cancel_button.Top = $program_form.Height - $cancel_button.Height - 20
    $cancel_button.ForeColor = 'Black'
    $cancel_button.BackColor = 'White'
    $cancel_button.FlatStyle = 'Flat'
    $cancel_button.FlatAppearance.BorderColor = 'White'
    $cancel_button.DialogResult = "Cancel"
    $program_form.Controls.Add($cancel_button)
    
    $save_button = New-Object System.Windows.Forms.Button
    $save_button.Text = $admin_button_text
    $save_button.Width = 100
    $save_button.Height = 30
    $save_button.Left = $cancel_button.Left - $save_button.Width - 20
    $save_button.Top = $program_form.Height - $save_button.Height - 20
    $save_button.ForeColor = 'Black'
    $save_button.BackColor = 'White'
    $save_button.FlatStyle = 'Flat'
    $save_button.FlatAppearance.BorderColor = 'White'
    $save_button.DialogResult = "OK"
    $save_button.Add_Click({
        if ([string]::IsNullOrWhiteSpace($name_textbox.Text)) {
            [System.Windows.Forms.MessageBox]::Show("Task name cannot be empty!", "Error")
            return
        }

        if ($type_combo.SelectedItem -eq "-Standard Program-" -and [string]::IsNullOrWhiteSpace($path_textbox.Text)) {
            [System.Windows.Forms.MessageBox]::Show("Installation file path cannot be empty!", "Error")
            return
        }
        
        if ($type_combo.SelectedItem -eq "-Standard Program-") {
            $newPath = Move-ExecutableToCentral -sourcePath $path_textbox.Text
            if (-not $newPath) {
                [System.Windows.Forms.MessageBox]::Show("Failed to move executable file", "Error")
                return
            }
            $path_textbox.Text = $newPath
        }
    })
    $program_form.Controls.Add($save_button)

    $type_combo.Add_SelectedIndexChanged({
        $selected = $type_combo.SelectedItem
        
        if ($selected -eq "-Standard Program-") {
            $name_textbox.ReadOnly = $false
            $path_textbox.ReadOnly = $false
            $switch_textbox.ReadOnly = $false
            $verify_textbox.ReadOnly = $false
            
            $name_textbox.Text = ""
            $path_textbox.Text = ""
            $switch_textbox.Text = ""
            $verify_textbox.Text = ""
        }
        elseif ($predefinedPrograms.ContainsKey($selected)) {
            $task = $predefinedPrograms[$selected]
            $name_textbox.Text = $selected
            
            if ($task.ContainsKey("FilePath")) { $path_textbox.Text = $task.FilePath }
            if ($task.ContainsKey("SilentSwitch")) { $switch_textbox.Text = $task.SilentSwitch }
            if ($task.ContainsKey("VerificationPath")) { $verify_textbox.Text = $task.VerificationPath }
            
            $isFunction = ($task.Type -eq "Function")
            $name_textbox.ReadOnly = $false
            $path_textbox.ReadOnly = $isFunction
            $switch_textbox.ReadOnly = $isFunction
            $verify_textbox.ReadOnly = $isFunction
        }
    })
    
    if ($mode -eq "Edit" -and $programToEdit) {
        $name_textbox.Text = $programToEdit.Name
        
        if ($programToEdit.Type -eq "Program") {
            $name_textbox.Text = $programToEdit.Name
            $path_textbox.Text = $programToEdit.FilePath
            $switch_textbox.Text = $programToEdit.SilentSwitch
            $verify_textbox.Text = $programToEdit.VerificationPath
        }
        else {
            $found = $false
            foreach ($key in $predefinedPrograms.Keys) {
                if ($predefinedPrograms[$key].FunctionName -eq $programToEdit.FunctionName) {
                    $type_combo.SelectedItem = $key
                    $found = $true
                    break
                }
            }
            
            if (-not $found) {
                $type_combo.SelectedItem = $programToEdit.FunctionName
            }
        }
    }
    else {
        $type_combo.SelectedIndex = 0
    }

    $program_form.Add_Load({
        $script:currentTaskLabel.Left = ($form.Width / 2) - ($script:currentTaskLabel.Width / 2)
    })

    $program_form.AcceptButton = $save_button
    $program_form.CancelButton = $cancel_button
    
    $result = $program_form.ShowDialog($form)
    $dialogResult = $result -eq [System.Windows.Forms.DialogResult]::OK
    
    if ($dialogResult) {
        if ($mode -eq "Add") {
            $new_program = [InstalledProgram]::new()
            $new_program.Name = $name_textbox.Text
            
            if ($predefinedPrograms.ContainsKey($type_combo.SelectedItem)) {
                $task = $predefinedPrograms[$type_combo.SelectedItem]
                
                if ($task.Type -eq "Function") {
                    $new_program.Type = "Function"
                    $new_program.FunctionName = $task.FunctionName
                }
                else {
                    $new_program.Type = "Program"
                    $new_program.FilePath = $path_textbox.Text
                    $new_program.SilentSwitch = $switch_textbox.Text
                    $new_program.VerificationPath = $verify_textbox.Text
                }
            }
            else {
                $new_program.Type = "Program"
                $new_program.FilePath = $path_textbox.Text
                $new_program.SilentSwitch = $switch_textbox.Text
                $new_program.VerificationPath = $verify_textbox.Text
            }
            
            $group.Programs.Add($new_program)
            return $true
        }
        elseif ($mode -eq "Edit" -and $programToEdit) {
            $programToEdit.Name = $name_textbox.Text
            
            if ($predefinedPrograms.ContainsKey($type_combo.SelectedItem)) {
                $task = $predefinedPrograms[$type_combo.SelectedItem]
                
                if ($task.Type -eq "Function") {
                    $programToEdit.Type = "Function"
                    $programToEdit.FunctionName = $task.FunctionName
                    $programToEdit.FilePath = $null
                    $programToEdit.SilentSwitch = $null
                    $programToEdit.VerificationPath = $null
                }
                else {
                    $programToEdit.Type = "Program"
                    $programToEdit.FilePath = $path_textbox.Text
                    $programToEdit.SilentSwitch = $switch_textbox.Text
                    $programToEdit.VerificationPath = $verify_textbox.Text
                    $programToEdit.FunctionName = $null
                }
            }
            else {
                $programToEdit.Type = "Program"
                $programToEdit.FilePath = $path_textbox.Text
                $programToEdit.SilentSwitch = $switch_textbox.Text
                $programToEdit.VerificationPath = $verify_textbox.Text
                $programToEdit.FunctionName = $null
            }
            return $true
        }
    }
    return $false
}

function Show-InstallationPanel {
    param([string]$group_name)
    
    $script:currentGroup = $group_name
    $group = $global:ProgramGroups[$group_name]
    
    $task_panel.Controls.Clear()
    
    $back_button = New-Object System.Windows.Forms.Button
    $back_button.Text = "Back"
    $back_button.Width = 150
    $back_button.Height = 40
    $back_button.Left = 20
    $back_button.Top = ($form.Height - $back_button.Height) - 20
    $back_button.BackColor = '#8c321e'
    $back_button.ForeColor = 'White'
    $back_button.FlatStyle = 'Flat'
    $back_button.FlatAppearance.BorderSize = 0
    $back_button.Add_Click({
        $home_panel.Visible = $true
        $task_panel.Visible = $false
    })
    $task_panel.Controls.Add($back_button)

    $boot_logo_button = New-Object System.Windows.Forms.Button
    $boot_logo_button.Text = "Change Boot Logo"
    $boot_logo_button.Width = 150
    $boot_logo_button.Height = 40
    $boot_logo_button.Left = $back_button.Right + 20
    $boot_logo_button.Top = ($form.Height - $boot_logo_button.Height) - 20
    $boot_logo_button.BackColor = '#8c321e'
    $boot_logo_button.ForeColor = 'White'
    $boot_logo_button.FlatStyle = 'Flat'
    $boot_logo_button.FlatAppearance.BorderSize = 0
    $boot_logo_button.Add_Click({
        $result = [System.Windows.Forms.MessageBox]::Show("Are you sure you want to change the boot logo? This will require a system restart to take effect.", "Change Boot Logo", [System.Windows.Forms.MessageBoxButtons]::YesNo, [System.Windows.Forms.MessageBoxIcon]::Question)
        if ($result -eq "Yes") {
            $change_boot_logo_path = "$PSScriptRoot\bootLogo.ps1"
            Start-Process -FilePath powershell.exe `
                -ArgumentList "-WindowStyle Hidden -NoProfile -ExecutionPolicy Bypass -File `"$change_boot_logo_path`"" `
                -NoNewWindow
        }
    })
    $task_panel.Controls.Add($boot_logo_button)

    $square = New-Object System.Windows.Forms.Panel
    $square.Width = 20
    $square.Height = 330
    $square.Left = $form.Width-$square.Width
    $square.Top = $form_title.Bottom + 8
    $task_panel.Controls.Add($square)

    $programs_panel = New-Object System.Windows.Forms.FlowLayoutPanel
    $programs_panel.Width = 779
    $programs_panel.Height = 325
    $programs_panel.Left = 20
    $programs_panel.Top = $form_title.Bottom + 10
    $programs_panel.AutoScroll = $true
    $programs_panel.BackColor = 'White'
    $programs_panel.BorderStyle = 'None'
    $task_panel.Controls.Add($programs_panel)
    $script:programs_panel = $programs_panel

    foreach ($program in $group.Programs) {
        $program_card = Create-ProgramCard -program $program
        $programs_panel.Controls.Add($program_card)
    }
        
    $script:progress_bar = New-Object System.Windows.Forms.ProgressBar
    $script:progress_bar.Width = $form.Width - 40
    $script:progress_bar.Height = 25
    $script:progress_bar.Left = ($form.Width / 2) - ($script:progress_bar.Width / 2)
    $script:progress_bar.Top = $programs_panel.Bottom + 35
    $script:progress_bar.Style = 'Continuous'         
    $script:progress_bar.ForeColor = [System.Drawing.Color]::Green
    $script:progress_bar.Minimum = 0
    $script:progress_bar.Value = 0
    $task_panel.Controls.Add($script:progress_bar)

    $script:currentTaskLabel = $null

    $script:currentTaskLabel = New-Object System.Windows.Forms.Label
    $script:currentTaskLabel.Text = ""
    $script:currentTaskLabel.BackColor = 'Transparent'
    $script:currentTaskLabel.Font = New-Object System.Drawing.Font("Segoe UI", 12, [System.Drawing.FontStyle]::Bold)
    $script:currentTaskLabel.AutoSize = $true
    $script:currentTaskLabel.Left = ($form.Width / 2) - ($script:currentTaskLabel.Width / 2)
    $script:currentTaskLabel.Top = $programs_panel.Bottom + 10
    $script:currentTaskLabel.TextAlign = 'MiddleCenter'
    $task_panel.Controls.Add($script:currentTaskLabel)

    $add_program_button = New-Object System.Windows.Forms.Button
    $add_program_button.Width = $programs_panel.Width/4.24
    $add_program_button.Height = 40
    $add_program_button.Text = "+"
    $add_program_button.BackColor = '#f1c68e'
    $add_program_button.ForeColor = 'Black'
    $add_program_button.FlatStyle = 'Flat'
    $add_program_button.FlatAppearance.BorderColor = 'white'
    $add_program_button.Font = New-Object System.Drawing.Font("Arial", 25)
    $add_program_button.Tag = $group_name
    $add_program_button.Visible = $global:IsAdmin
    $add_program_button.Add_Click({
        $result = Show-ProgramForm -mode "Add" -group_name $this.Tag
        if ($result) {
            $group = $global:ProgramGroups[$script:currentGroup]
            Update-ProgramsPanel -group $group
        }
    })
    $programs_panel.Controls.Add($add_program_button)

    $start_button = New-Object System.Windows.Forms.Button
    $start_button.Width = 150
    $start_button.Height = 40
    $start_button.Left = $form.Width - $start_button.Width-20
    $start_button.Top = $form.Height - $start_button.Height - 20
    $start_button.Text = "Start"
    $start_button.BackColor = '#8c321e'
    $start_button.ForeColor = 'White'
    $start_button.FlatStyle = 'Flat'
    $start_button.FlatAppearance.BorderSize = 0
    $start_button.Add_Click({
        Start-Installation -programs_panel $programs_panel
    })
    $task_panel.Controls.Add($start_button)

    $select_all_button = New-Object System.Windows.Forms.Button
    $select_all_button.Width = 150
    $select_all_button.Height = 40
    $select_all_button.Left = $start_button.Left - $select_all_button.Width - 20
    $select_all_button.Top = $form.Height - $select_all_button.Height - 20
    $select_all_button.Text = "Select All"
    $select_all_button.BackColor = '#8c321e'
    $select_all_button.ForeColor = 'White'
    $select_all_button.FlatStyle = 'Flat'
    $select_all_button.FlatAppearance.BorderSize = 0
    $select_all_button.Add_Click({
        $selectedCount = 0
        $totalPrograms = 0
        
        foreach ($program_button in $programs_panel.Controls) {
            if ($program_button -is [System.Windows.Forms.Button] -and $null -ne $program_button.Tag -and $program_button.Text -ne "+") {
                $button_tag = $program_button.Tag
                if ($button_tag.GetType().Name -eq "Hashtable" -and $button_tag.ContainsKey("Selected")) {
                    $totalPrograms++
                    if ($button_tag.Selected) {
                        $selectedCount++
                    }
                }
            }
        }
        
        $newState = ($selectedCount -lt $totalPrograms)
        
        foreach ($program_button in $programs_panel.Controls) {
            if ($program_button -is [System.Windows.Forms.Button] -and $null -ne $program_button.Tag -and $program_button.Text -ne "+") {
                $button_tag = $program_button.Tag
                if ($button_tag.GetType().Name -eq "Hashtable" -and $button_tag.ContainsKey("Selected")) {
                    $button_tag.Selected = $newState
                    
                    if ($newState) {
                        $program_button.BackColor = '#8c321e'
                        $program_button.ForeColor = 'White'
                        $program_button.Font = New-Object System.Drawing.Font("Segoe UI", 12, [System.Drawing.FontStyle]::Bold)
                    } else {
                        $program_button.BackColor = '#f1c68e'
                        $program_button.ForeColor = 'Black'
                        $program_button.Font = New-Object System.Drawing.Font("Segoe UI", 12)
                    }
                }
            }
        }
    })
    $task_panel.Controls.Add($select_all_button)
    
    $form.Add_KeyDown({
        if ($_.Control -and $_.KeyCode -eq "A") {
            $_.SuppressKeyPress = $true
            
            $selectedCount = 0
            $totalPrograms = 0
            
            foreach ($program_button in $programs_panel.Controls) {
                if ($program_button -is [System.Windows.Forms.Button] -and $null -ne $program_button.Tag -and $program_button.Text -ne "+") {
                    $button_tag = $program_button.Tag
                    if ($button_tag.GetType().Name -eq "Hashtable" -and $button_tag.ContainsKey("Selected")) {
                        $totalPrograms++
                        if ($button_tag.Selected) {
                            $selectedCount++
                        }
                    }
                }
            }
            
            $newState = ($selectedCount -lt $totalPrograms)
            
            foreach ($program_button in $programs_panel.Controls) {
                if ($program_button -is [System.Windows.Forms.Button] -and $null -ne $program_button.Tag -and $program_button.Text -ne "+") {
                    $button_tag = $program_button.Tag
                    if ($button_tag.GetType().Name -eq "Hashtable" -and $button_tag.ContainsKey("Selected")) {
                        $button_tag.Selected = $newState
                        
                        if ($newState) {
                            $program_button.BackColor = '#8c321e'
                            $program_button.ForeColor = 'White'
                            $program_button.Font = New-Object System.Drawing.Font("Segoe UI", 12, [System.Drawing.FontStyle]::Bold)
                        } else {
                            $program_button.BackColor = '#f1c68e'
                            $program_button.ForeColor = 'Black'
                            $program_button.Font = New-Object System.Drawing.Font("Segoe UI", 12)
                        }
                    }
                }
            }
        }
    })

    $movement_box = New-Object System.Windows.Forms.Panel
    $movement_box.Width = $form.Width
    $movement_box.Height = $form_title.Bottom
    $movement_box.Location = New-Object System.Drawing.Point(0, 0)
    $movement_box.Add_MouseDown($script:drag_handler)
    $task_panel.Controls.Add($movement_box)
    
    $home_panel.Visible = $false
    $task_panel.Visible = $true
}

function Start-Installation {
    param([System.Windows.Forms.FlowLayoutPanel]$programs_panel)

    $selected_programs = @()
    $selected_functions = @()

    foreach ($ctrl in $programs_panel.Controls) {
        if ($ctrl -is [System.Windows.Forms.Button] -and $null -ne $ctrl.Tag -and $ctrl.Text -ne "+") {
            $button_tag = $ctrl.Tag
            if ($button_tag.GetType().Name -eq "Hashtable" -and $button_tag.ContainsKey("Selected") -and $button_tag.Selected) {
                if ($button_tag.Program.Type -eq "Program") {
                    $selected_programs += $button_tag.Program
                }
                elseif ($button_tag.Program.Type -eq "Function") {
                    $selected_functions += $button_tag.Program
                }
            }
        }
    }

    if (($selected_programs.Count + $selected_functions.Count) -eq 0) {
        [System.Windows.Forms.MessageBox]::Show('No tasks selected!', 'Warning')
        return
    }

    $total = $selected_programs.Count + $selected_functions.Count
    $script:progress_bar.Maximum = $total
    $script:progress_bar.Value   = 0
    $script:progress_bar.Step    = 1
    $script:currentTaskLabel.Text = ''
    $script:currentTaskLabel.Left = ($form.Width/2) - ($script:currentTaskLabel.Width/2)
    $form.Cursor = [System.Windows.Forms.Cursors]::WaitCursor
    [System.Windows.Forms.Application]::DoEvents()

    $results = @{
        SuccessfulPrograms  = [System.Collections.Generic.List[string]]::new()
        FailedPrograms      = [System.Collections.Generic.List[hashtable]]::new()
        SuccessfulFunctions = [System.Collections.Generic.List[string]]::new()
        FailedFunctions     = [System.Collections.Generic.List[hashtable]]::new()
    }

    foreach ($prog in $selected_programs) {
        $script:currentTaskLabel.Text = "Installing $($prog.Name)..."
        $script:currentTaskLabel.Left = ($form.Width/2) - ($script:currentTaskLabel.Width/2)
        [System.Windows.Forms.Application]::DoEvents()

        if ($prog.VerificationPath -match '^AppData') {
            $prog.VerificationPath = Join-Path -Path $env:USERPROFILE -ChildPath $prog.VerificationPath
        }

        if ($prog.VerificationPath -and (Test-Path $prog.VerificationPath)) {
            $results.FailedPrograms.Add(@{Name = $prog.Name; Error = 'Already installed'})
        }
        else {
            try {
                $installerPath = Join-Path -Path $PSScriptRoot -ChildPath $prog.FilePath

                if ($installerPath.ToLower().EndsWith(".msi")) {
                    $arguments = @(
                        "/i"
                        "`"$installerPath`""
                        "/qn"
                        "/norestart"
                        "LICENSE_ACCEPTED=TRUE"
                    )
                    kill-process
                    Start-Sleep -Seconds 2
                    & msiexec.exe @arguments | Out-Null
                    Start-Sleep -Seconds 2
                }

                elseif ($installerPath.ToLower().EndsWith(".exe")) {
                    kill-process
                    Start-Sleep -Seconds 2
                    Start-Process "$installerPath" -ArgumentList "$($prog.SilentSwitch)" -Wait | Out-Null
                    Start-Sleep -Seconds 2
                }
                else {
                    throw "Unsupported file type: $($prog.FilePath)"
                }

                if ($prog.VerificationPath -and (Test-Path $prog.VerificationPath)) {
                    $results.SuccessfulPrograms.Add($prog.Name)
                } else {
                    $results.FailedPrograms.Add(@{Name=$prog.Name; Error='Failed to install'})
                }
            }
            catch {
                $results.FailedPrograms.Add(@{Name=$prog.Name; Error=$_.Exception.Message})
            }
        }

        $script:progress_bar.PerformStep()
        [System.Windows.Forms.Application]::DoEvents()
    }

    if ($selected_functions.Count -gt 0) {
        try { . $script:functionsPath }
        catch {
            foreach ($fn in $selected_functions) {
                $results.FailedFunctions.Add(@{Name=$fn.FunctionName; Error='Cannot load functions file'})
                $script:progress_bar.PerformStep()
                [System.Windows.Forms.Application]::DoEvents()
            }
        }
        foreach ($fn in $selected_functions) {
            function Set-taskLabel {
                param($doing)
                $script:currentTaskLabel.Text = $doing
                $script:currentTaskLabel.Left = ($form.Width/2) - ($script:currentTaskLabel.Width/2)
                [System.Windows.Forms.Application]::DoEvents()
            }
            try {
                & $fn.FunctionName
                if ($failed -eq 0) {
                    $results.SuccessfulFunctions.Add($fn.FunctionName)
                } else {
                    $results.FailedFunctions.Add(@{Name=$fn.FunctionName; Error=$failed})
                }
            } catch {
                $results.FailedFunctions.Add(@{Name="$fn.FunctionName"; Error=$_.Exception.Message})
            }
            $script:progress_bar.PerformStep()
            [System.Windows.Forms.Application]::DoEvents()
        }
    }

    $script:currentTaskLabel.Text = 'All tasks completed.'
    $script:currentTaskLabel.Left = ($form.Width/2) - ($script:currentTaskLabel.Width/2)
    [System.Windows.Forms.Application]::DoEvents()
    $form.Cursor = [System.Windows.Forms.Cursors]::Default

    Show-SummaryReport -Results $results
}

function Start-Installation {
    param([System.Windows.Forms.FlowLayoutPanel]$programs_panel)

    $selected_programs = @()
    $selected_functions = @()

    foreach ($ctrl in $programs_panel.Controls) {
        if ($ctrl -is [System.Windows.Forms.Button] -and $null -ne $ctrl.Tag -and $ctrl.Text -ne "+") {
            $button_tag = $ctrl.Tag
            if ($button_tag.GetType().Name -eq "Hashtable" -and $button_tag.ContainsKey("Selected") -and $button_tag.Selected) {
                if ($button_tag.Program.Type -eq "Program") {
                    $selected_programs += $button_tag.Program
                }
                elseif ($button_tag.Program.Type -eq "Function") {
                    $selected_functions += $button_tag.Program
                }
            }
        }
    }

    if (($selected_programs.Count + $selected_functions.Count) -eq 0) {
        [System.Windows.Forms.MessageBox]::Show('No tasks selected!', 'Warning')
        return
    }

    
    $total = $selected_programs.Count + $selected_functions.Count
    $script:progress_bar.Maximum = $total
    $script:progress_bar.Value   = 0
    $script:progress_bar.Step    = 1
    $script:currentTaskLabel.Text = ''
    $script:currentTaskLabel.Left = ($form.Width/2) - ($script:currentTaskLabel.Width/2)
    $form.Cursor = [System.Windows.Forms.Cursors]::WaitCursor
    [System.Windows.Forms.Application]::DoEvents()

    $results = @{
        SuccessfulPrograms  = [System.Collections.Generic.List[string]]::new()
        FailedPrograms      = [System.Collections.Generic.List[hashtable]]::new()
        SuccessfulFunctions = [System.Collections.Generic.List[string]]::new()
        FailedFunctions     = [System.Collections.Generic.List[hashtable]]::new()
    }

    foreach ($prog in $selected_programs) {
        $script:currentTaskLabel.Text = "Installing $($prog.Name)..."
        $script:currentTaskLabel.Left = ($form.Width/2) - ($script:currentTaskLabel.Width/2)
        [System.Windows.Forms.Application]::DoEvents()

        if ($prog.VerificationPath -match '^AppData') {
            $prog.VerificationPath = Join-Path -Path $env:USERPROFILE -ChildPath $prog.VerificationPath
        }

        if ($prog.VerificationPath -and (Test-Path $prog.VerificationPath)) {
            $results.FailedPrograms.Add(@{Name = $prog.Name; Error = 'Already installed'})
        }
        else {
            try {
                $installerPath = Join-Path -Path $PSScriptRoot -ChildPath $prog.FilePath

                if ($installerPath.ToLower().EndsWith(".msi")) {
                    $arguments = @(
                        "/i"
                        "`"$installerPath`""
                        "/qn"
                        "/norestart"
                        "LICENSE_ACCEPTED=TRUE"
                    )
                    kill-process
                    Start-Sleep -Seconds 2
                    & msiexec.exe @arguments | Out-Null
                    Start-Sleep -Seconds 2
                }

                elseif ($installerPath.ToLower().EndsWith(".exe")) {
                    kill-process
                    Start-Sleep -Seconds 2
                    Start-Process "$installerPath" -ArgumentList "$($prog.SilentSwitch)" -Wait | Out-Null
                    Start-Sleep -Seconds 2
                }
                else {
                    throw "Unsupported file type: $($prog.FilePath)"
                }

                if ($prog.VerificationPath -and (Test-Path $prog.VerificationPath)) {
                    $results.SuccessfulPrograms.Add($prog.Name)
                } else {
                    $results.FailedPrograms.Add(@{Name=$prog.Name; Error='Failed to install iCloud.'})
                }
            }
            catch {
                $results.FailedPrograms.Add(@{Name=$prog.Name; Error=$_.Exception.Message})
            }

        }

        $script:progress_bar.PerformStep()
        [System.Windows.Forms.Application]::DoEvents()
    }

    if ($selected_functions.Count -gt 0) {
        try { . $script:functionsPath }
        catch {
            foreach ($fn in $selected_functions) {
                $results.FailedFunctions.Add(@{Name=$fn.FunctionName; Error='Cannot load functions file'})
                $script:progress_bar.PerformStep()
                [System.Windows.Forms.Application]::DoEvents()
            }
        }
        foreach ($fn in $selected_functions) {
            function Set-taskLabel {
                param($doing)
                $script:currentTaskLabel.Text = $doing
                $script:currentTaskLabel.Left = ($form.Width/2) - ($script:currentTaskLabel.Width/2)
                [System.Windows.Forms.Application]::DoEvents()
            }
            try {
                & $fn.FunctionName
                if ($failed -eq 0) {
                    $results.SuccessfulFunctions.Add($success)
                } else {
                    $results.FailedFunctions.Add(@{Name=$fn.FunctionName; Error=$failed})
                }
            } catch {
                $results.FailedFunctions.Add(@{Name="$fn.FunctionName"; Error=$_.Exception.Message})
            }
            $script:progress_bar.PerformStep()
            [System.Windows.Forms.Application]::DoEvents()
        }
    }

    $script:currentTaskLabel.Text = 'All tasks completed.'
    $script:currentTaskLabel.Left = ($form.Width/2) - ($script:currentTaskLabel.Width/2)
    [System.Windows.Forms.Application]::DoEvents()
    $form.Cursor = [System.Windows.Forms.Cursors]::Default

    Show-SummaryReport -Results $results
}

function Show-SummaryReport {
    param($Results)
    
    $script:mainPanel = New-Object System.Windows.Forms.Panel
    $script:mainPanel.Dock = "Fill"
    $script:mainPanel.BackColor = "Transparent"
    $script:mainPanel.AutoScroll = $true
    $script:mainPanel.Visible = $false
    $form.Controls.Add($script:mainPanel)
    
    $titleLabel = New-Object System.Windows.Forms.Label
    $titleLabel.Text = "SUMMARY REPORT"
    $titleLabel.Font = New-Object System.Drawing.Font("Segoe UI", 14, [System.Drawing.FontStyle]::Bold)
    $titleLabel.Location = New-Object System.Drawing.Point(20, 20)
    $titleLabel.AutoSize = $true
    $titleLabel.Add_MouseDown($script:drag_handler)
    $script:mainPanel.Controls.Add($titleLabel)
    
    $movement_box = New-Object System.Windows.Forms.Panel
    $movement_box.Width = $form.Width
    $movement_box.Height = 59
    $movement_box.Location = New-Object System.Drawing.Point(0, 0)
    $movement_box.Add_MouseDown($script:drag_handler)
    $script:mainPanel.Controls.Add($movement_box)

    $successPanel = New-Object System.Windows.Forms.Panel
    $successPanel.Width = $form.Width - 40
    $successPanel.Height = 220
    $successPanel.Left = $form.Width / 2 - $successPanel.Width / 2
    $successPanel.Top = 60
    $successPanel.BackColor = "White"
    $successPanel.BorderStyle = 'FixedSingle'
    $successPanel.Font = New-Object System.Drawing.Font("Segoe UI", 10, [System.Drawing.FontStyle]::Bold)
    $successPanel.ForeColor = [System.Drawing.Color]::Green
    $successPanel.AutoScroll = $true
    $successPanel.Padding = New-Object System.Windows.Forms.Padding(10)    
    $script:mainPanel.Controls.Add($successPanel)
    
    $innerY = 10
    if ($Results.SuccessfulPrograms.Count -gt 0 -or $Results.SuccessfulFunctions.Count -gt 0) {
        if ($Results.SuccessfulPrograms.Count -gt 0) {
            foreach ($program in $Results.SuccessfulPrograms) {
                $programLabel = New-Object System.Windows.Forms.Label
                $programLabel.Text = "$program installed successfully"
                $programLabel.Left = 20
                $programLabel.Top = $innerY
                $programLabel.AutoSize = $true
                $programLabel.ForeColor = [System.Drawing.Color]::Green
                $successPanel.Controls.Add($programLabel)
                $innerY += 25
            }
        }
        if ($Results.SuccessfulFunctions.Count -gt 0) {
            foreach ($function in $Results.SuccessfulFunctions) {
                $functionLabel = New-Object System.Windows.Forms.Label
                $functionLabel.Text = "$function"
                $functionLabel.Location = New-Object System.Drawing.Point(20, $innerY)
                $functionLabel.AutoSize = $true
                $functionLabel.ForeColor = [System.Drawing.Color]::Green
                $successPanel.Controls.Add($functionLabel)
                $innerY += 25
            }
        }
    } else {
        $noSuccessLabel = New-Object System.Windows.Forms.Label
        $noSuccessLabel.Text = "No successful items"
        $noSuccessLabel.Location = New-Object System.Drawing.Point(10, $innerY)
        $noSuccessLabel.AutoSize = $true
        $successPanel.Controls.Add($noSuccessLabel)
    }
    
    $failurePanel = New-Object System.Windows.Forms.Panel
    $failurePanel.Width = $form.Width - 40
    $failurePanel.Height = 220
    $failurePanel.Left = $form.Width / 2 - $failurePanel.Width / 2
    $failurePanel.Top = $successPanel.Bottom + 20
    $failurePanel.BackColor = "White"
    $failurePanel.BorderStyle = 'FixedSingle'
    $failurePanel.Font = New-Object System.Drawing.Font("Segoe UI", 10, [System.Drawing.FontStyle]::Bold)
    $failurePanel.ForeColor = [System.Drawing.Color]::Red
    $failurePanel.AutoScroll = $true
    $failurePanel.Padding = New-Object System.Windows.Forms.Padding(10)
    $script:mainPanel.Controls.Add($failurePanel)

    $innerY = 10
    if ($Results.FailedPrograms.Count -gt 0 -or $Results.FailedFunctions.Count -gt 0) {
        if ($Results.FailedPrograms.Count -gt 0) {
            foreach ($program in $Results.FailedPrograms) {
                $programLabel = New-Object System.Windows.Forms.Label
                $programLabel.Text = "$($program.Name)"
                $programLabel.Left = 20
                $programLabel.Top = $innerY
                $programLabel.AutoSize = $true
                $programLabel.ForeColor = [System.Drawing.Color]::Red
                $failurePanel.Controls.Add($programLabel)
                
                $errorLabel = New-Object System.Windows.Forms.Label
                $errorLabel.Text = "Error: $($program.Error)"
                $errorLabel.Left = $programLabel.Right
                $errorLabel.Top = $programLabel.Top
                $errorLabel.AutoSize = $true            
                $errorLabel.ForeColor = [System.Drawing.Color]::DarkRed
                $failurePanel.Controls.Add($errorLabel)
                $innerY += 25
            }
        }
        
        if ($Results.FailedFunctions.Count -gt 0) {
            foreach ($function in $Results.FailedFunctions) {
                $functionLabel = New-Object System.Windows.Forms.Label
                $functionLabel.Text = "$($function.Name)"
                $functionLabel.Left = 20
                $functionLabel.Top = $innerY
                $functionLabel.AutoSize = $true
                $functionLabel.ForeColor = [System.Drawing.Color]::Red
                $failurePanel.Controls.Add($functionLabel)
                
                $errorLabel = New-Object System.Windows.Forms.Label
                $errorLabel.Text = "Error: $($function.Error)"
                $errorLabel.Left = $functionLabel.Right
                $errorLabel.Top = $functionLabel.Top
                $errorLabel.AutoSize = $true            
                $errorLabel.ForeColor = [System.Drawing.Color]::DarkRed
                $failurePanel.Controls.Add($errorLabel)
                $innerY += 25
            }
        }
    } else {
        $noFailureLabel = New-Object System.Windows.Forms.Label
        $noFailureLabel.Text = "No items with issues"
        $noFailureLabel.Location = New-Object System.Drawing.Point(10, $innerY)
        $noFailureLabel.AutoSize = $true
        $failurePanel.Controls.Add($noFailureLabel)
    }
    
    $ok_button = New-Object System.Windows.Forms.Button
    $ok_button.Text = "OK"
    $ok_button.Size = New-Object System.Drawing.Size(150, 40)
    $ok_button.Left = $form.Width - $ok_button.Width - 20
    $ok_button.Top = $form.Height - $ok_button.Height - 20
    $ok_button.Font = New-Object System.Drawing.Font("Segoe UI", 10, [System.Drawing.FontStyle]::Bold)
    $ok_button.FlatStyle = "Flat"
    $ok_button.FlatAppearance.BorderSize = 0
    $ok_button.BackColor = "#8c321e"
    $ok_button.ForeColor = "White"
    $ok_button.Cursor = [System.Windows.Forms.Cursors]::Hand
    $ok_button.Add_Click({
        $script:mainPanel.Visible = $false
        $task_panel.Visible = $true
        $uhb_logo.Visible = $true
        $form_title.Visible = $true
    })
    $script:mainPanel.Controls.Add($ok_button)
    
    $script:mainPanel.Visible = $true
    $task_panel.Visible = $false
    $uhb_logo.Visible = $false
    $form_title.Visible = $false
}

Load-SavedData

$form.Add_FormClosing({
    try {
        $groups_array = [System.Collections.ArrayList]::new()
        foreach ($key in $global:ProgramGroups.Keys) {
            $groups_array.Add($global:ProgramGroups[$key]) | Out-Null
        }
        $groups_array | Export-Clixml -Path $script:savePath -Force
    }
    catch {
        [System.Windows.Forms.MessageBox]::Show("Failed to save data: $_", "Error")
    }
})
    
[void]$form.ShowDialog()

if (-not (Test-Path "$env:USERPROFILE\Desktop\apexoneagent.msi")) {
    if (Test-Path "$PSScriptRoot\setupFiles\apexoneagent.msi") {
        Copy-Item -Path "$PSScriptRoot\setupFiles\apexoneagent.msi" -Destination "$env:USERPROFILE\Desktop\apexoneagent.msi" -Force
    }
}

if (
    (Test-Path "$env:USERPROFILE\Desktop\Google Docs.lnk") -and
    (Test-Path "$env:USERPROFILE\Desktop\Google Sheets.lnk") -and
    (Test-Path "$env:USERPROFILE\Desktop\Google Slides.lnk")
) {
    Remove-Item "$env:USERPROFILE\Desktop\Google Docs.lnk" -ErrorAction SilentlyContinue
    Remove-Item "$env:USERPROFILE\Desktop\Google Sheets.lnk" -ErrorAction SilentlyContinue
    Remove-Item "$env:USERPROFILE\Desktop\Google Slides.lnk" -ErrorAction SilentlyContinue
    Copy-Item "C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Google Drive.lnk" -Destination "$env:USERPROFILE\Desktop"
    Stop-Process -Name explorer -Force
}