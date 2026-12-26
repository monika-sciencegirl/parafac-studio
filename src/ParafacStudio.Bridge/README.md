# ParafacStudio.Bridge

A small program that lets an app written in another language use the engine in `ParafacStudio.Core`. The Mac app starts it in the background.

One JSON object per line. Requests go to standard input, answers come from standard output, and anything else goes to standard error.

```
-> {"id":1,"cmd":"open","folder":"/Users/me/MyProject"}
<- {"id":1,"type":"result","result":{ ...state... }}
-> {"id":2,"cmd":"run","step":"all"}
<- {"id":2,"type":"progress","text":"Step 1  Files"}
<- {"id":2,"type":"result","result":{ ...state... }}
```

Every request gets exactly one final answer: `result`, `error` (with `message`) or `stopped`. `progress` can come before it. `error` and `stopped` also carry the current `state`.

| Command | Fields | Result |
|---|---|---|
| `hello` | | `protocol`, `version` |
| `create`, `open`, `demo` | `folder` (full path). `demo` needs a folder without data; a new project is fine | state |
| `state`, `rescan` | | state |
| `add` | `paths` (files or folders, full paths), `kind` (optional) | state |
| `setFile` | `key`, and one or more of `include`, `kind`, `batch`, `group`, `dilution`, `doc` (the last four as text) | state |
| `describe` | | every setting and figure option, in groups, with label, explanation, type and choices |
| `set` | `target` (`settings` or `plot`), `name`, `value` as text | state |
| `standardLook` | | state, with the standard figure style |
| `run` | `step`: `check`, `correct`, `model`, `validate`, `report` or `all` | state |
| `select` | `components` | state |
| `chart` | `name`, `width`, and `sample` (from 0) for `raw`, `stages` and `residual` | `width`, `height`, `svg` |
| `figure` | `source` and `item` (from 0), as listed in `figures` of the state. With `rotation` and `tilt` a quick preview of another view | `width`, `height`, `svg`, and `automatic`: what is used for the axis values that are empty |
| `leaveOut` | | state, without the samples that the validation flagged |
| `indices` | | tables of the optical indices |
| `saveIndices` | `file` (full path of an xlsx file) | state |
| `reportFigures` | | all charts of the report as SVG |
| `word` | `images`: a folder with these charts as `0.png`, `1.png` and so on | state. Writes report.docx next to report.html |
| `about` | | `version`, `terms` |
| `help` | `question` (optional) | `words`, `topics` with their `lines`. With a question, only the lines that answer it |
| `stop` | | nothing. Stops running and waiting requests |

Charts: `raw`, `stages`, `diagnostics`, `components`, `spectra`, `influence`, `residual`, `splits`, `wavelengths`, `fmax`.

Requests are handled one after another, except `stop`, `help`, `describe` and `about`, which are answered at once.

The help text comes from `Guide.cs` in the engine. `MacHelp.cs` changes the lines that describe the Windows app. The program ends when standard input is closed. A number that does not exist (NaN) is sent as `null`.

Test: `python3 src/ParafacStudio.Bridge/test_bridge.py <path of parafac-bridge>`
