# MSVC 2012 x86 (`cl 17.00.61030`, 32-bit target)

The 32-bit compiler of the same release as `compilers/msvc2012/`. It has a `c2.dll` of its own: version 17.00.61030, preferred base `50d60000`,
sha256 `7f69b270f9671b0741fbc237660876b01e9053608d7d9a5f52fd1efaa119b865`. Addresses in this folder are those of that file.

State: notes on four parts: the register allocator, the stack slots of locals, the scheduler and the choice of the calls that are expanded. There is no model and no reader yet, so nothing here is built.

| Folder | Content |
|---|---|
| `docs/rc_passes.md` | what is known about these parts, how it was checked, what is open |
| `docs/map/routines.tsv` | the routines the notes name; same columns as for `msvc2012` |
| `data/probes.jsonl` | the test functions the notes name by key, with the code the compiler made of them (`/O2`; `/O2 /EHsc` for `sched\|unwind\|state`, `/O1` for `inl\|o1_..`); same fields as for `msvc2012` |
