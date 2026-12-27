# Local Windows-only key handoff for review-stripe-sandbox.py. No key arguments.
param([switch]$Forget)
$ErrorActionPreference = 'Stop'
$directory = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'LigaCup'
$file = Join-Path $directory 'LIGA6B1-sandbox.dpapi'
if ($Forget) {
    if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    return
}

Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName System.Security
$window = [Windows.Window]::new()
$window.Title = 'LIGA CUP | Stripe sandbox only'
$window.Width = 485
$window.SizeToContent = 'Height'
$window.WindowStartupLocation = 'CenterScreen'
$window.ResizeMode = 'NoResize'
$panel = [Windows.Controls.StackPanel]::new()
$panel.Margin = '22'
$window.Content = $panel
$label = [Windows.Controls.TextBlock]::new()
$label.Text = "Paste the dedicated LIGA CUP sandbox secret key (sk_test_)."
$label.FontSize = 14
$label.Margin = '0,0,0,12'
$entry = [Windows.Controls.PasswordBox]::new()
$entry.Padding = '6'
$entry.MaxLength = 256
$notice = [Windows.Controls.TextBlock]::new()
$notice.TextWrapping = 'Wrap'
$notice.Margin = '0,12,0,16'
$notice.Text = 'Windows will encrypt this key for your user account outside the repository. It is for local Checkout, test refunds and webhook checks only. Close this window to cancel.'
$save = [Windows.Controls.Button]::new()
$save.Content = 'Save sandbox key locally'
$save.Padding = '10,6'
$save.HorizontalAlignment = 'Right'
$save.IsDefault = $true
foreach ($control in @($label, $entry, $notice, $save)) { [void]$panel.Children.Add($control) }
$window.Add_ContentRendered({ [void]$entry.Focus() })
$save.Add_Click({
    if ($entry.Password -cnotmatch '\Ask_test_[a-zA-Z0-9_]{16,220}\z') {
        $entry.Clear()
        $notice.Text = 'Only a sandbox secret key starting with sk_test_ is accepted. No live or publishable keys.'
        return
    }
    $bytes = [Text.Encoding]::ASCII.GetBytes($entry.Password)
    $entry.Clear()
    try {
        $sealed = [Security.Cryptography.ProtectedData]::Protect($bytes, $null, 'CurrentUser')
        [void][IO.Directory]::CreateDirectory($directory)
        [IO.File]::WriteAllBytes($file, $sealed)
        $window.DialogResult = $true
    } catch {
        $notice.Text = 'Could not save with Windows data protection. Close this dialog and check your profile.'
    } finally { [Array]::Clear($bytes, 0, $bytes.Length) }
})
if ($window.ShowDialog() -ne $true) { exit 1 }
Write-Output 'Sandbox credential protected for this Windows user.'
