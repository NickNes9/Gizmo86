param(
    [Parameter(Mandatory)]
    [string]$LogPath
)

$ErrorActionPreference = 'Stop'
Select-String -LiteralPath $LogPath -Pattern @(
    'LifeMeter trace #',
    'LifeMeter (holder seek|placed new pip|max-only cache invalidated)',
    'HUD transition tick=',
    'PC front-end message',
    'PC New Game start',
    'PC level (load request|arrival candidate)',
    'HUD (inventory (hidden|resumed)|cached inventory replay (suppressed|resumed))',
    'live inventory request',
    'Launch Pitfall requested|Preparing Pitfall|Pitfall launched|Gameplay level observed',
    'Cheat action (requested|result)',
    'LifeMeter max-only native refresh',
    'LifeMeter native tick completed',
    'HUD diagnostic player_amount_update_observation_only',
    'HUD render groups changed'
) | ForEach-Object { '{0}: {1}' -f $_.LineNumber, $_.Line }
