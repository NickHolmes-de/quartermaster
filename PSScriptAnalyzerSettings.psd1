@{
    # The default rules run, plus the formatting rules below.
    IncludeDefaultRules = $true

    ExcludeRules        = @(
        # Messages are written with Write-Host on purpose, so that the pipeline carries only a script's result.
        'PSAvoidUsingWriteHost'

        # pwsh reads UTF-8 without a BOM; only Windows PowerShell 5.1 needs one.
        'PSUseBOMForUnicodeEncodedFile'

        # A common cmdlet's positional arguments (Join-Path $root 'artifacts' $Ship) and a script's own
        # helper read better without names; review checks the rest (languages/powershell.md "The Style").
        'PSAvoidUsingPositionalParameters'
    )

    Rules               = @{
        # Each function a module exports has comment-based help above it, so that Get-Help shows it.
        PSProvideCommentHelp       = @{
            Enable                  = $true
            ExportedOnly            = $true
            BlockComment            = $true
            VSCodeSnippetCorrection = $false
            Placement               = 'before'
        }

        PSPlaceOpenBrace           = @{
            Enable             = $true
            OnSameLine         = $true
            NewLineAfter       = $true
            IgnoreOneLineBlock = $true
        }

        PSPlaceCloseBrace          = @{
            Enable             = $true
            NewLineAfter       = $true
            IgnoreOneLineBlock = $true
            NoEmptyLineBefore  = $false
        }

        PSUseConsistentIndentation = @{
            Enable              = $true
            IndentationSize     = 4
            PipelineIndentation = 'IncreaseIndentationForFirstPipeline'
            Kind                = 'space'
        }

        PSUseConsistentWhitespace  = @{
            Enable                          = $true
            CheckInnerBrace                 = $true
            CheckOpenBrace                  = $true
            CheckOpenParen                  = $true
            CheckOperator                   = $true
            CheckPipe                       = $true
            CheckPipeForRedundantWhitespace = $false
            CheckSeparator                  = $true
            CheckParameter                  = $false
            IgnoreAssignmentOperatorInsideHashTable = $true
        }
    }
}
