# The expression optimizer (OptFuncExpr)

What c2.dll 17.00.61030 does to the arithmetic of a function before it is turned into machine operations. Everything here was read in the compiler's code and written as a program that makes the same
instruction list (`src/model/Expr*.cs`, `Mem.cs`, `Quest.cs`; every method names the routine it stands for). How it was checked stands at the end. Numbers of opcodes and fields: `rc_passes.md`, section on the layout.

## 1. When it runs, what it takes and gives

`OptFuncExpr` 100a74b0 runs twice in every optimized function:

| call | from | mode |
|---|---|---|
| first | `Vectorize_Finish` 1009b380, in the middle of the global optimizer (behind the SSA pass and the vectorizer, in front of the second round of copy removal) | 1 |
| second | `dop2_PreLowerGlobalOpts` 1004ef00, behind the global optimizer and in front of lowering | 2 |

It takes the instruction list, in which every operation has one instruction and hands its result on in a temporary. It gives a list of the same kind with other instructions. It never moves anything across a statement: the
unit is one expression, from the instruction that stores into a variable, into memory or into a call argument down to the loads.

- **A root** is every instruction whose result is no temporary, and the operand of a return, a branch, a switch and an `__assume`. For a branch the root is the compare.
- **What may stand inside a tree** (`OptExpr2` 100b92d0, `OptEndOfPureExpr` 100b9590): operations without an effect of their own. A call, an intrinsic, a volatile access, a division that has to keep its trap, a copy of a
  structure: there the tree ends, and the operands of that instruction are trees of their own. Parentheses (0x517, only made for real numbers) end a tree too.
- **Temporaries**: every node that is made gets a new temporary, every node that goes away frees its own (`SymFree`), and the next one made gets the freed one with its number. This is invisible in the code, but the numbers
  of the symbols decide the order of operands in later passes. `OptInsertUnary` 1004cc20 and `OptInsertConvert` 1004cbb0 make two temporaries for each node; the first one is never used and never freed.

## 2. The tree

`OptBuildTree` 100b8db0 puts the defining instructions in the places of the operands. Three things happen on the way:

1. A chain of the same commutative operation of the same type becomes one node with many operands: `a + b + c` is one sum of three. Real numbers only for operations where the grouping does not matter; sums and products of
   real numbers keep their grouping, also under /fp:fast.
2. `a - b` becomes `a + (-b)` for whole numbers.
3. Where the types of node and operand differ (other than by sign) a conversion is put in between.

So the grouping and the order the source had, `(a + b) + c` against `a + (c + b)`, and `a - b + c` against `a + c - b`, are gone from here on.

## 3. The rounds

`OptPureExpr` 100ab090 works on one tree until nothing changes any more. More than 1,000 turns end the compiler with a fatal error.

| round | per turn, from the bottom up | goal |
|---|---|---|
| 1 | sort the operands, local rules, fold constants, then from the top down spread products, shifts and masks over the sums below | everything becomes a sum of products |
| 2 | the same without spreading, with common factors pulled out and conversions pulled up | shared parts are calculated once |
| 3 | push widening conversions down, pull signs out, local rules, fold constants | operands get the width of the result |
| last | sums get their subtractions back, sort once more | |

Only for compares are common factors looked for in round 1 as well. For real numbers factors are pulled out only when operation 5 of the float model is allowed (section 10).

## 4. The order of operands

Every operand has a key of 32 bits: depth of the tree below it (8 bits), number of its leaves (8 bits), a hash of its content (16 bits). `FactCanonSort` 100ac2c0 sorts the operands of commutative operations by falling key.

- A variable has one leaf and depth 0, a constant nothing. So deep operands come first, then variables by their hash, constants last.
- The hash of a variable is made of the number of its symbol (a load through a pointer: of its distance and the hash of the pointer's calculation). Between two variables the order therefore follows the numbers the compiler gave them,
  that is the order in which they came into being, not their order in the expression.
- A call counts 7, an intrinsic 5 levels of depth.
- A node that was copied starts with key 0.

`a + b` and `b + a` give the same list. Which of the two stands first in the machine code says something about the variables (which was declared or used first), nothing about the expression.

## 5. The local rules (`OptPeeps` 100aca70)

`x`, `y` any trees, `c`, `d`, `n` constants. Whole numbers only, where nothing else is said. "Without effect" means: no call, no volatile access inside; where a value disappears that has an effect, the effect stays as an
instruction of its own (section 12).

| node | rule |
|---|---|
| any | an operand of the same commutative operation is merged into the node; `x + 0`, `x - 0`, `x \| 0`, `x ^ 0`, `x << 0`, `x >> 0`, `x * 1`, `x / 1`, `x & ~0` are `x`; `x * 0`, `x & 0` are 0, `x \| ~0` is `~0` |
| conversion | `(T)(A)x` is `(T)x` unless A is narrower than both, or the step over A changes the sign on the way (unsigned A from a signed x, or signed A from an unsigned x of the same width); from a real x only when A and T agree in width and sign; a conversion to the own type goes away |
| `~x` | `~~x` is `x`; `~-x` is `x - 1` |
| `-x` | the sign goes into the operand where that is possible (section 6) |
| `x + y` | `x + -x` is 0; `&v[i] - &v[j]` of one variable is the distance |
| `x - y` | `x - x` is 0, `0 - x` is `-x`, difference of two addresses in one variable is a number |
| `x << c`, `x >> c` | two shifts in the same direction: the counts are added. There and back: a mask and one shift by the difference; signed `(x << 24) >> 24` is `(char)x` (width 8, 16 or 32 left over). A count at or above the width: 0, or for signed right shifts a shift by width - 1 |
| `(x * c) << d` | one product |
| `m >> 8*k` | in the second call, `m` a global or something read through a pointer: the narrower load at `m + k`, if one or two bytes (two only at even places) are left. The same for `m >> 8*k & 0xff` and `& 0xffff` with an unsigned mask |
| `x & y`, `x \| y` | the constants below lose the bits nobody wants (section 7); `x >> n \| x << width-n` (n constant or `width - n` calculated) is a rotate intrinsic, `_rotr` or `_rotl` after the direction with the smaller count |
| `x ^ ~0` | `~x` |
| `x * y`, `x / y` | an operand `x << c` of a product with a constant becomes `x * 2^c`; `x / 2^n` is `x >> n` when unsigned or provably not negative; a factor -1 and signs go outside; an unsigned constant whose negative is smaller is turned round if the sign finds another place |
| `x % y` | `x % 1` is 0; unsigned `x % 2^n` is `x & (2^n - 1)`; `x % -y` signed is `x % y` |
| `x == c` | `(x & bit) == bit` is `(x & bit) != 0`; `(t ? c : d) == c` is `t` (section 9) |
| `t ? x : y` | `t ? x : x` is `x`; `x != 0 ? x : 0` is `x`; `(x & bit) ? c : d` with c and d differing in one bit: the bit is moved to its new place, no choice left |

`OptIsPositive` 1016f2d0, "provably not negative": a constant without sign bit; an `&` with one such operand; a widening from a narrower unsigned type, or any conversion to at least the same width of something that is not negative; `>>`
of something that is not negative, and an unsigned `>>` by a constant. Nothing else: no variable, no sum, no product, no quotient, no remainder.

One branch in `OptFoldShifts` 1016f3a0 can never run: it asks for a difference of counts that is a multiple of 8 and equal to 2.

## 6. Signs

`OptTryNeg` 100747c0 asks a tree whether it can take a minus, with a level that says how much may be paid for it:

- a node `-x` always (the two cancel), a product or quotient if one of its factors can (each factor at rising level), a left shift if the shifted value can, a sum never;
- a whole-number constant whose negative is the smaller number (both read without sign): unsigned ones always, signed ones from level 1; other signed ones from level 2; the rest at level 3. Never: 0, the smallest signed number,
  unsigned constants of 8 bytes;
- a difference if its first operand can: `-(x - y)` is `-x + y`;
- a real constant if it is negative, at level 1 always;
- `~x` at level 3 only: `-(~x)` is `x + 1`;
- a conversion passes the question on if no bit gets lost.

At the end (`OptFinalPeeps` 10074590) a sum gets its subtractions back: the first operand without a sign goes to the front, then every operand that can lose its sign is subtracted. `a + b - c + d` becomes `(a + b - c) + d`: one
sum up to the first subtraction, then one operation after the other. A sum of nothing but negated operands is the negation of the sum.

## 7. Masks

`OptPushCstMask` 1016fa40 goes down from an `&` or a shift with the set of bits that are wanted. Every constant it meets loses the other bits, or gets them all set if that is the smaller number. So the constant in the machine
code need not be the one in the source: `(x + 0x1234) & 0xff` adds 0x34. Below a sum everything up to the highest wanted bit is wanted.
In a sum of two, bits that lie below the lowest bit wanted and below the lowest bit of the constant beside it are not wanted either.

`OptBitfieldStores` 10170680: `m = m & ~mask | v << s` where the mask is one, two or four whole bytes stores these bytes only.

`x & c | y & ~c` becomes `(x ^ y) & c ^ y` (`FactXor` 100af650), in the second call; for sums already in the first. Both masks may still sit under a shift.

## 8. Common factors

`Factoring` 100ae870 looks at a node for factors its operands share, first for variables (`FactVar` 100aec40), then for constants (`FactConst` 100af4d0):

| node | what counts as a factor |
|---|---|
| `+` | `x*y + x*z` is `x * (y + z)`; `x << c` counts as `x * 2^c`; a sign in front of a product does not matter |
| `&` | `(x \| y) & (x \| z)`; `(x << n) & (y << n)`; the same for `>>` |
| `\|`, `^` | `(x & y) \| (x & z)`; shifts by the same count |
| compare, second call only | `x >> c == y >> c` is `(x & mask) == (y & mask)`; `(x & c) == (y & c)` is `((x ^ y) & c) == 0`; shifts to the left only for `==` and `!=` or unsigned types |

With three operands and more, or when one of the first two is itself such a node, the factors are counted first, and the one that occurs most often is taken. It is taken only together with the operands that stand directly behind each other after the sort; the search ends at the first
one that does not share it. Of constants the larger one goes first; it has to be a multiple of the other (`6*x + 3*y` is `3 * (2*x + y)`); for masks one has to contain the other. A factor with an effect is never shared.

Spreading (`OptTdCanonTree` 1004c1f0, round 1) is the opposite: `(x + y) * c`, `(x + y) << c`, `(x | y) & c`, `(x ^ y) & c`, `(x & y) << c`, `(x | y) >> c` go into the operands, with exactly one constant and nothing else beside
the sum (or sums, for a product). For unsigned constants in the sum the product must not lose bits. `(a & b) | c` is never spread.

## 9. Selects and compares

`(t ? c : d) == c` becomes `t` or its opposite. If the result is itself the condition of another select, this happens only when that select can be done without a jump (`MscIsQuestionable` 100ce380 with the prices of the three patterns
`sbb`, `setcc`, `cmov`; `src/model/Quest.cs`).

## 10. Real numbers

What may be done is asked with a number at one place, `FPMOperationIsAllowed` 1010ac10:

| allowed | operation numbers | what hangs on them here |
|---|---|---|
| not under /fp:strict | 2, 7, 0xd, 0xe, 0x15, 0x20 | 7: `x / 2^n` is `x * 2^-n`; 0xe: constants are calculated; 0x20: `(double)f < 1.0` is `f < 1.0f` |
| only under /fp:fast | 3, 4, 5, 6, 0xc, 0x10, 0x11, 0x13, 0x14, 0x17, 0x18, 0x1f | 3: `x + 0.0`, `x - x`, `x + -x`, `0.0 - x`; 5: common factors; 6: `x / c` is `x * (1/c)`, `x * (1/y)` is `x / y`; 0x1f: operations of widened floats are done in float |
| precise and strict | 8, 0xf, 0x21 | 0x21: a result that fits 4 bytes exactly is kept as float |
| only strict | 9 | |
| never | 1, 0xa, 0xb | |

- `x * 1.0` and `x / 1.0` are `x` in every model.
- Under /fp:fast `(double)f * (double)g` becomes `(double)(f * g)` (`OptPopFloatConvert` 101ddb30), also with a constant that fits a float, and `(float)sin((double)f)` becomes `sinf(f)`. Not when the whole expression is wanted as a double:
  then its topmost operation stays in double.
- Constants are kept as doubles with the note whether 4 bytes hold them exactly. Two constants are the same when their 8 bytes are the same (so 0.0 and -0.0 are two), under /fp:fast when their values are equal.
- Conversions of constants: real to a signed whole number goes through 32 bits (outside the range: 0x80000000), to an unsigned one through 64 bits; from and to 8-byte whole numbers the compiler does not calculate at all.
- A division by the constant 0.0 is never calculated. Without /fp:fast neither is an operation with a constant 0.0.

A curiosity with a visible effect: under /fp:fast `(4.0 * f) - (4.0 * f)` with `f` a float and with the parentheses written is not folded to 0, while the same with `4.0f` is. The conversion and the
parentheses around the product change places and share one operand object
afterwards; when the conversion moves out of the product, this object becomes a link in the operand list of the difference, and the comparison of the two products sees a node with two results.

## 11. Conversions of whole numbers

- **Narrowing goes down** (`OptPushShortConvert` 1004c6a0, round 1): `(char)(a + b)` is `(char)a + (char)b`, for `~ - + * & | ^`, for `<<` from four bytes or fewer to one or two, for both values of a select. A load reads less, a variable is read in part. Not
  through `>>`, `/`, `%`.
- **Widening comes up** in round 2 (`OptPopLengthConvert` 1004bbf0): `(int)a & (int)b` is `(int)(a & b)` for `& | ^`, `>>` (8-byte ones only with a constant
  count below 32) and compares, when both sides fit the narrow type (a constant: when it does not change by being cut). This is why `c == 5` for a `char` compares 8 bits.
- **Widening goes down** in round 3 (`OptPushLengthConvert` 10170d30): to 4 or 8 bytes; for `& | ^`, `>>` (not from a signed to an unsigned type) and selects of constants always, for `+ - *` and negation only inside an address, only from 4 signed bytes, and only if the sum is not one of unsigned
  numbers (which may wrap). So `p[i + 1]` with an `int i` becomes `*(p + (__int64)i * 4 + 4)`, with an `unsigned i` it does not.

## 12. Back into the list

`OptLeftWeightTree` 100abf60 gives all nodes new keys, `OptRebuildTuples` 100a9020 writes the instructions in front of what stood behind the root.

- **Order of calculation**: of two operands the one with the larger key is calculated first, whatever side of the operator it stood on. Not for real numbers: there the left one comes first. The arguments of a call are calculated from the last
  to the first; the address of a store after the value that is stored.
- A node with more than two operands becomes a chain, `((a + b) + c) + d` in the order of the sorted operands.
- **Conversions** (`RdrAddCvts` 10149ae0, the same routine the reader uses): of two conversions behind each other one is enough where it gives the same value; to a type that is not wider no instruction is made, the operand is simply read
  in the smaller width; from less than 4 bytes to a real number, or from less than 8 bytes to more than 8, it goes by way of an int. If nothing is left to do, the instruction that made the operand writes the result itself.
- A copy of something onto itself goes away. What is left over as a single operand becomes a copy into the target.
- **Effects**: an intrinsic without a reader that has an effect stays without a result. A volatile read whose value is not wanted any more is read into a temporary variable.

## 13. What this means for the way back

Gone for good, so nothing in the machine code can tell it: grouping and order inside a chain of one operation; `a - b` against `a + -b`; `x * 8` against `x << 3`; `x / 4` against `x >> 2` for unsigned numbers; `x % 8` against `x & 7`; whether a
shared factor was written once or twice; the exact constant under a mask; `(x >> a) >> b` against `x >> (a + b)`; `~x` against `x ^ -1`; whether a compare of chars was written with ints.

What stays visible:

- the ends of the trees: a variable that is written keeps its own instruction, and nothing is moved across it. A constant that was not folded, a factor that was not pulled out or a mask that kept useless bits says that a variable (or a
  call, or a volatile access) stood in between;
- for real numbers the grouping and the order of the operands;
- the width: narrow arithmetic on what was loaded wider says that the result was cut in the source, and the width at which a variable is written is its type;
- the order in which the operands were calculated: the larger one first. An order that does not fit the keys says that a part was calculated in a statement of its own.

## 14. How it was checked

`bin/rc prove OptFuncExpr SAMPLE` stops the real compiler in front of each call, lets the model work on a copy of its memory, lets the compiler go on, and compares the two lists instruction by instruction: opcodes, types, symbols, constants, order.

| material | calls that change the list | model right | calls that change nothing | model right |
|---|---|---|---|---|
| 417 known functions, all fields of the tuples compared, not only what the later passes read | 811 | 811 | 23 | 23 |
| 2,575 further known functions, not used while the model was made | 3,134 | 3,134 | 2,016 | 2,016 |
| 189,566 random functions written by a program, eight kinds of switches (/O1, /O2, /fp:fast, /fp:strict ..), expressions up to 6 deep | 256,374 | 256,373 | 122,758 | 122,758 |

The random functions reach branches that no known function reaches. They found seventeen places where the model was wrong although all known functions came out right; each was then read in the compiler's code and corrected, and the files concerned were run again. One call is left: the numbering of the temporaries in one expression with two shifts under /O1 /fp:fast.

A later check compared more: the order of all operands of an instruction, flags of targets, marks for the next pass. It found four places where the model did the right thing in the wrong way:

- A common factor that is taken out (`FactGetCommonFactor` 1004d580) is a plain copy (`Tuple::Copy` 100dacf0): its temporaries stay the same. Only an expression that is needed twice (`OptDupPureTree` 101aed70) gets new temporaries.
- When the target of an instruction is replaced, what stands behind it stays: the set of a volatile load, the second result of a division.
- The operand that comes out of parentheses is copied, and a copy is never marked as the last use.
- The registers of an address stand behind all other operands, behind the alias set of a call too (`AppendSrcInstrMemRefRegs` 100bcd90).

Read but not modelled, the model stops there with an error: managed code; shifts of values wider than 8 bytes; a volatile structure as an operand of a conversion; three rare cases of `SduRemoveTuple` 10184a00 and one of `SduRemoveNoEffect`
10128100 with several operands. The compiler itself runs for ever, or out of stack, on some expressions with a rotate of 8 bytes that is cut to 4 bytes and used twice as a factor; the model does the same.
