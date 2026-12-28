# What is known about the compiler (cl 17.00.61030, x86 target)

Only what differs from `compilers/msvc2012/docs/rc_passes.md`, or was checked again here, is written down. "x64" means the notes and the model in that folder.

## 1. Register allocation (`NColor` 50e56830), 2026-12-28

### 1.1 How it was checked

The running compiler was recorded: every value with its range, its priority and the register it got, and every register the walk in
`NColDeterminePhysregAvail` 50e57de0 looked at. The recorder and the first description of the allocator are those of c2scope
(https://github.com/NoahBPeterson/c2scope, MIT, made for x64). The test functions are invented, most of them by a random generator. They hold nothing from a game.

| Check | Right | Of |
|---|---:|---:|
| Priority of a value inside one block | 13,333 | 13,333 |
| Priority of a value over several blocks | 8,112 | 8,130 |
| Integer register (bytes included), by the walk of 1.3 | 17,798 | 17,799 |
| `xmm` register, first free one in the order | 4,263 | 4,263 |

The first three come from 1,875 functions, the last from 480 others with `float` and `double`. Only choices where a register was free over the whole life of the value
are counted; how a value is split is not modelled (1.4). Of the 18 wrong priorities 13 belong to split values, 3 to values that lost a part of their range, 2 are not explained. The one wrong
register comes from the recording, which does not log a second reserved register.

These numbers say that the recorded decisions follow the rules. They were counted with scripts outside this repository. A check like `rc prove` for this compiler does not exist yet.
Where a rule turns into advice about source code, a pair of small functions was compiled as well, and its key is given (`ra|..`).

### 1.2 Which value is served first

`NColPrioritizeCandidates` 50eebe40. As on x64: `float` before integers, then values of one block, then values of several blocks, then values made from constants only.
Inside a class the higher priority goes first, on a tie the value that begins first.

- One block: the priority is the length of the function minus the length of the life. How often the value is used does not count.
- Several blocks: uses weighted by loop depth, less the cost of each block the value is live in. A value that is live in two pieces inside one block counts its uses once and pays for every further piece.
- In a function with a loop, the best value of several blocks goes in front of all one-block integers when its priority is more than 16 times the best of theirs.
  One-block priorities grow with the function, so code behind a loop can swap registers inside it: `ra|order|code_after_loop|a` and `|b`.

### 1.3 Which register it gets

A register the value is copied to or from comes first, if it is free over the whole life (`ra|pref|returned|a`: the returned value takes `eax`, the pointers move on). Otherwise the walk decides:

| Kind | Order |
|---|---|
| 32-bit | `eax ecx edx esi edi`, then `ebx`, then `ebp` |
| one byte | `al cl dl bl ah ch dh bh` |
| `float`, `double` | `xmm0` to `xmm7` |

Different from x64:

1. **`ebx` and `ebp` are fallbacks.** The table says `ebx ebp esi edi`, but the walk only remembers the first of these two that is free and looks on.
   So a value kept over a call goes to `esi` or `edi` first.
2. **Nothing is passed over because it was free a moment ago.** x64 leaves out a scratch register that was released right in front of the value. `p->next->next->next` stays in `eax` here
   (`ra|order|chain|a`); the x64 compiler takes `rax`, `rcx`, `rax`.
3. **The step "already used in this function"** in `NColMdGetPrefRegOrder` 50e58bb0, which moves saved registers forward on x64, looks at `eax`, `ecx` and `edx` only. Read in the code, not tried with a probe.
4. **Bytes.** An `int` that is also used as a byte can only be in `eax`, `ecx`, `edx` or `ebx`. Over a call that leaves `ebx` alone (`ra|byte|one|b`; stored as a `short`, `|a`, it is in `esi`), and of two such values one
   goes to the stack while `esi` and `edi` are free (`ra|byte|two_ints|b`). Two `char` locals share `ebx` as `bl` and `bh`, and with three one of them goes to the stack (`ra|byte|three_chars|b`).

### 1.4 When there are not enough registers

- In one block the value with the longest way from its definition to its last use is served last and goes to the stack, however often it is used: `ra|spill|longest|a` (a value with five uses), `|b`
  (only its last use moved up: another value goes).
- A value that is used in front of a loop and behind it, but not in it, gives its register up for the loop. It is stored where it is defined and loaded again behind the loop:
  `ra|spill|idle_in_loop|a`; with a use in the loop, `|b`, it stays, and another value is stored.
- `v = p + 1` kept over calls is computed once when `p` is not needed any more, and again at every use when it is: `ra|spill|recomputed|a` and `|b`.

Not read: how `NColBestCoverage` 50dc9230 weighs the parts of a split value.

### 1.5 `float` values

- Of two locals in one block the one that lives longer gets the higher `xmm` number: `ra|float|longest|a` and `|b`. Order of declaration and number of uses made no difference in 12 variants.
- No `xmm` register survives a call, so a value needed behind one is stored: `ra|float|over_call|a`.
- **Constant: register or memory operand.** With three or more uses in one stretch between calls it is loaded into a register, with fewer every use reads memory: `ra|float|third_use|a` (two uses, call, one use) and `|b`
  (three uses, then the call). In a loop one use is enough (`|one_in_loop`). A loop elsewhere in the function does not lower the limit (`|two_in_function_with_loop`), other than section 12 for x64 lets
  one expect, where the load is cheaper in a function with loops. Not explained: with two uses in an `if`, a call and two uses in a second `if`, the first two
  read a register and the others memory (`|two_and_two_in_ifs`). Compiled only; `NColProcessCandidate` was not read for this.

### 1.6 The stack slot of a parameter

A stored value or a local whose address is taken moves into the slot of a parameter that is no longer needed, but only when the parameter was read in an expression (`p + 1`, a member, a test, a copy).
Passing it on unchanged does not count: `ra|slot|parameter|a` against `|b`, where the local needs a slot of its own (`push ecx`). Compiled only; `StackPack` was not read for this.

### 1.7 What the code says about the source

- `eax` and `ecx` swapped in a loop, everything else equal: something behind the loop is missing or too much (1.2).
- Another value on the stack than expected: the place of a definition or of a last use is different, not the number of uses (1.4).
- `ebx` although `esi` or `edi` is free: the value is used as a byte somewhere (1.3).
- Two `xmm` registers swapped: the other local is used last (1.5).
- A constant loaded into a register outside a loop: three or more uses in that stretch (1.5).
- A frame 4 bytes smaller than expected: a parameter was used in an expression before its slot was taken over (1.6).

### 1.8 Open

- Splitting (`NColBestCoverage`), and what `MeasureBytePressure` 50eb3c60 does.
- The x87 stack (`/arch:IA32`), vector code, `/O1` beyond single tests.
- The scheduler, inlining, the frame apart from 1.6.
