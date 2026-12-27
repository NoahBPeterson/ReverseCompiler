# MSVC 2012 x64 (`cl 17.00.61030`, `c2.dll`)

Baseline compiler implementation for ReverseCompiler. Everything specific to Visual C++ 2012 x64 lives in this directory so future compiler versions can be added alongside it under `compilers/<version>/`.

## Layout

| Folder | Content |
|---|---|
| `model/` | Forward model of `c2.dll 17.00.61030` (`BytesFromStream`: IL stream through modules 02–21 to finished bytes and unwind/exception tables) |
| `rc/` | Reverse compiler modules and compiler-inspection tools for MSVC 2012 (`rcread`, `rclow`, `rcun`, `rcprint`, `rctrace`, `c2asm`, etc.) |
| `scripts/` | Analysis, verification, and map-generation scripts (`ccmap`, `modlist`, `doccheck`, `passdiff`, etc.) |
| `docs/` | Pass documentation (`rc_passes.md`, `gopt.md`, `lower.md`, `encode.md`, `pipeline.md`, `inverse/`) and routine/test maps (`map/routines.tsv`, `map/status.tsv`, `map/tests.tsv`) |
| `data/` | Compiler-specific lookup tables (`intrin.json`, `opnames.json`, `vecops.json`, `probes.jsonl`) |
