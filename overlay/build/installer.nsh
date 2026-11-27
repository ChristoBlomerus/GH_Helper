; GhCoach installer hooks (docs/phase-1-plan.md §3.4).
; Install puts the Gloomhaven plugin (and BepInEx when the game has none) into the game folder; uninstall takes exactly that out again.
; Both call the bundled host, whose `mod` command does the work and prints one line. A failure here never stops the app itself from
; installing or uninstalling: the user is told, and the overlay still starts.

!define GHCOACH_HOST "$INSTDIR\resources\host\GhCoach.Host.exe"

!macro customInstall
  ghcoachInstallAgain:
  nsExec::ExecToStack /TIMEOUT=60000 '"${GHCOACH_HOST}" mod install'
  Pop $0
  Pop $1
  ${if} $0 == 0
    DetailPrint "Game plugin: $1"
  ${elseIf} ${Silent}
    DetailPrint "Game plugin was not installed (exit $0): $1"
  ${elseIf} $0 == 4
    MessageBox MB_RETRYCANCEL|MB_ICONINFORMATION "Gloomhaven is running. Close it to install the GhCoach plugin, then choose Retry." IDRETRY ghcoachInstallAgain
  ${else}
    MessageBox MB_OK|MB_ICONINFORMATION "GhCoach is installed, but its Gloomhaven plugin was not.$\r$\n$\r$\n$1$\r$\n$\r$\nThe overlay will start but sees no game events until the plugin is installed. Run this installer again to retry."
  ${endIf}
!macroend

!macro customUnInstall
  ; An update runs the old uninstaller first and the new installer right after; the plugin is upgraded in place, not removed.
  ${ifNot} ${isUpdated}
    ghcoachRemoveAgain:
    nsExec::ExecToStack /TIMEOUT=60000 '"${GHCOACH_HOST}" mod remove'
    Pop $0
    Pop $1
    ${if} $0 == 0
      DetailPrint "Game plugin: $1"
    ${elseIf} $0 == 3
      DetailPrint "Gloomhaven was not found, so there is no plugin to remove."
    ${elseIf} ${Silent}
      DetailPrint "Game plugin was not removed (exit $0): $1"
    ${elseIf} $0 == 4
      MessageBox MB_RETRYCANCEL|MB_ICONINFORMATION "Gloomhaven is running. Close it to remove the GhCoach plugin, then choose Retry." IDRETRY ghcoachRemoveAgain
    ${else}
      MessageBox MB_OK|MB_ICONINFORMATION "GhCoach was uninstalled, but its plugin could not be removed from Gloomhaven.$\r$\n$\r$\n$1$\r$\n$\r$\nIt is harmless; the game runs as before."
    ${endIf}
  ${endIf}
!macroend
