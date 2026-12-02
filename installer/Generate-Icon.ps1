<#
.SYNOPSIS
    Kept for older instructions: regenerates assets\Steerium.ico (and the PNG).
    The mark itself now lives in Brand.ps1; see Generate-Brand.ps1.
#>
[CmdletBinding()]
param()
$here = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
& (Join-Path $here 'Generate-Brand.ps1') -Only icon