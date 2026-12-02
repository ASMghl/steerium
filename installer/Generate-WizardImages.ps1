<#
.SYNOPSIS
    Kept for the release bundler: regenerates the Inno Setup wizard bitmaps.
    The mark itself now lives in Brand.ps1; see Generate-Brand.ps1.
#>
[CmdletBinding()]
param([string]$OutputDir)
$here = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
if ($OutputDir) { & (Join-Path $here 'Generate-Brand.ps1') -Only wizard -WizardOutputDir $OutputDir }
else { & (Join-Path $here 'Generate-Brand.ps1') -Only wizard }