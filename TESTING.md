# Testing Cantos PC Tuner

Everything here is read-only or works on throwaway data, so it's safe to run on your own PC. Build first with `build.ps1` (see the README).

## Test switches

- `CantosPCTuner.exe --selftest <file>` runs the self-test and writes PASS/FAIL lines to *file*; the exit code is 0 when everything passed. It needs `CANTOSPCTUNER_DATA` set to an empty folder so the real history and settings aren't touched. It checks:
  1. a tidy-up setting switched on, then undone back to the exact earlier values (absent, text and number values);
  2. a deleted start-up entry coming back;
  3. leftover removal (a registry key and a start-up value), both put back by one Undo;
  4. History keeping odd text (tabs, new lines, %, accents);
  5. the real tidy-up list reading without errors;
  6. the health score;
  7. the HTML report building and escaping text;
  8. the update check against the newest GitHub release (skipped offline);
  9. settings saved and read back;
  10. remembered choices deciding what the automatic cleans clean;
  11. the restore-point wrapper, with stand-ins for the real restore point;
  12. the "downloaded from the internet" mark found and removed;
  13. when weekly maintenance notifies;
  14. duplicates (same contents found once, same size with other contents not) and old downloads;
  15. Unlock & delete finding this program holding a file, and not after it's closed;
  16. start-up impact levels from a sample of Windows' measurements;
  17. battery health from a sample battery report;
  18. the health score history and its trend;
  19. the Spanish table (no text twice, same `{0}` values and line breaks as the English) and the language in use.

  The registry parts use `HKCU\Software\CantosPCTuner-SelfTest`, which is deleted afterwards. GitHub Actions runs the self-test on every build.
- `CantosPCTuner.exe --report <file>` runs the full scan and writes it to a text file.
- `CantosPCTuner.exe --leftovers <file> <name>` is a dry run of the leftover finder for programs matching *name*.
- `CantosPCTuner.exe --snapshot <folder> [--size 1280x700] [--scan-disk]` saves a picture of every page, the Disk space and Set up a PC tabs, the welcome note and the score history, optionally at a window size. With `--scan-disk` it scans the first drive instead.
- `CantosPCTuner.exe --offline-test <folder> [files…]` saves a few runtime installers into *folder* and checks their signatures and quiet-install switches. It installs nothing.
- `CantosPCTuner.exe --notify-test` shows the weekly maintenance notification with test text. It changes nothing.
- `--no-elevate` skips the administrator prompt. `--auto-clean` is what the weekly maintenance task runs.

## Environment variables

| Variable | What it does |
|---|---|
| `CANTOSPCTUNER_DATA=<folder>` | Keeps settings, History, backups, the score history and the action log in *folder* instead of `%LOCALAPPDATA%\CantosPCTuner`. |
| `CANTOSPCTUNER_OFFLINE=1` | Acts as if there's no internet. |
| `CANTOSPCTUNER_THEME=light` or `dark` | Overrides Windows' mode and Settings. |
| `CANTOSPCTUNER_LANG=en` or `es` | Overrides Windows' language and Settings. |
| `CANTOSPCTUNER_LANGLOG=<file>` | Writes every English text that was shown without a Spanish translation to *file*, one per line. Use it with `CANTOSPCTUNER_LANG=es` and `--snapshot`. |

## Spanish

Text is written in English in the code. `L.T("…")` looks up the Spanish in `src/LangEs.cs` and falls back to the English; `L.F("Removed {0} items", n)` does the same for text with values in it, so the Spanish can put the values where its grammar needs them. The shared helpers (buttons, labels, check boxes, column headers, tabs, the status line, questions and messages) translate their text themselves. Grid columns marked with `Ui.Tr(...)` translate the text in their cells.

To add or change a text:

1. Write the English through one of those helpers, or `L.T` / `L.F`. Don't build sentences by joining pieces: use one `L.F` format so the Spanish can reorder it.
2. Add the pair to `src/LangEs.cs`: the English exactly as written in the code, then the Spanish (Latin American, informal "tú"). Keep the same `{0}` values and `\n` line breaks.
3. Run the self-test (check 19 catches mismatched values and line breaks), then `--snapshot` with `CANTOSPCTUNER_LANG=es` and `CANTOSPCTUNER_LANGLOG` set, and read the log for anything still in English.

Spanish runs about a quarter longer than English, so check the pictures for text that's cut off. Notes under lists (`Ui.Hint`) and tool cards grow to fit; buttons and column headers don't.

## Example

```powershell
$env:CANTOSPCTUNER_DATA = "$env:TEMP\pctuner-test"; New-Item -ItemType Directory -Force $env:CANTOSPCTUNER_DATA | Out-Null
Start-Process bin\CantosPCTuner.exe -ArgumentList "--selftest `"$env:TEMP\selftest.txt`"" -Wait
Get-Content "$env:TEMP\selftest.txt"
```
