# agents/: working copies

A working copy is a complete program an agent can change without disturbing anybody:

| In `agents/NAME/` | |
|---|---|
| `src/` | the program's files, changed by the agent, with its own scripts in `src/scripts/` |
| `base/` | the same files as they were when the copy was made, never changed; a complete project too |
| `bin/`, `basebin/` | the two programs built from them |
| `notes.md` | what the agent found out |
| `patch.diff` | written by `rccopy diff NAME` |
| `merge/` | only during a merge: files with conflicts |
| `before/` | the project's files as they were before the merge |

    bin/rc rccopy make NAME       new copy, built
    bin/rc rccopy diff NAME       its changes
    bin/rc rccopy apply NAME      three-way merge into src/; with conflicts nothing is written, the marked files go to agents/NAME/merge
    bin/rc rccopy take NAME       accepts the resolved files of agents/NAME/merge

    dotnet publish agents/NAME/src        builds agents/NAME/bin/rc.exe again after a change

`agents/NAME/bin/rc first ..` measures the changed program, `bin/rc first ..` the project's. All copies share the data; heavy scripts take turns through `heavy.lock`.

`BRIEF.md` is the text every agent gets, plus its area and its list of examples.

## The two copies that are here

`flt` (float code) and `agg` (struct and block copies) are from the time of the Python program: `rc/` and `base/` hold Python modules, `run/` scripts, `notes.md` the findings. Both were merged into the Python reader on 2026-12-24 and are part
of `src/` since the port. They stay as the record of what was measured; `docs/compiler/rc_passes.md` 53 and 54 have the rules. The agents before them are in `docs/history/agents/`.
