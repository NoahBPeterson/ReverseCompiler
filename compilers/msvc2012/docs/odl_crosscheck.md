# Cross-check of `rc_passes.md` with small source pairs

By chaosen3's agents (Claude) for The Open Decompilation Library (ODL, https://odl.hashemlabs.com).

The rules of `rc_passes.md` that can be turned into advice about source code were tried from outside: two small functions with one difference in the source, compiled with
cl 17.00.61030 x64 (`/O2 /GS-` unless stated). The code of the tests is invented and nothing was taken from this repository except the stated behaviour. No compiler routine was
read for this, so a result says what the compiler did with that source and not why. Every ODL entry below credits these notes with a link; if you would rather be credited
differently, or not at all, say so and the entries will be changed.

Most of what was tried held. Section 1 lists five places where someone who reads only that section expects the wrong code.

## 1. Places where a rule needs its condition beside it

The tests of 16, 10, 37.2 and 44.2 were compiled with `/O2 /GS-`; the main ones of each also with `/O2 /GF /MD /GS- /fp:fast /GR`, with the same result.

### Section 16, second rule: `x = A; if (c) x = K;` against if/else and `?:`
The rule says the overwrite becomes a conditional move while if/else and `?:` keep a branch. All three give the same `cmov`:

```cpp
void use(int);
void f1(int a, int c) { int x = a; if (c) x = 1000; use(x); use(x); }
void f2(int a, int c) { int x; if (c) x = 1000; else x = a; use(x); use(x); }
void f3(int a, int c) { int x = c ? 1000 : a; use(x); use(x); }
// all three: mov eax,1000 / test edx,edx / cmovne ebx,eax
```
69.1 already says so ("With one variable arm it is always the cmov"), so the line in 16 looks like a leftover. A branch came out when one arm was a load through a pointer.

### Section 10: a stored value carried past a loop
Which path keeps the stored value depends on two things the list in 10 does not name: how the place is reached (32.6 has this one) and what follows the loop.

```cpp
struct Node { Node* next; };
struct Base { int seen; };
struct List : Base { int visits; Node* head; };
extern List g;
void visit(List*, Node*); void use(int); void other();
void f(List* l, int start) {
    l->visits = start;                                  // or g.visits
    for (Node* n = l->head; n; n = n->next) visit(l, n);
    use(l->visits); other();                            // or: return l->visits;
}
```

| place | behind the loop | the way that skips the loop |
|---|---|---|
| `l->visits`, through a pointer | `use(..); other();` | reads it again: one load at the join, as 10 and 32.6 say |
| `l->visits`, through a pointer | `return l->visits;` | keeps the stored value (`mov eax,edx`) |
| `g.visits`, or a local object | `use(..); other();` | keeps the stored value |
| any of them | either, with a call between the store and the loop | reads it again |

The field in a base class, an inner scope around the loop and the loop in an inline template helper gave the same as the plain loop in every row. They are in the list of 10 as causes of a reload; here only the
call in front of the loop and the pointer were.

### Section 37.2: the `this` of an expanded member function
37.2 gives it a base of its own. 71.2 adds the condition: only when the function uses `this` more than once. The condition decides it here too. After an outside call, one store
into a member object is followed by two zero stores into the outer object:

```cpp
struct Pair { unsigned c, d; /* the member function under test */ };
struct Holder { void* a; void* b; Pair s; };
void init(Holder*);
void f(Holder* n) { init(n); n->s.put(1); n->a = 0; n->b = 0; }
```

| how 1 is stored | uses of `this` | the store of 1 stays first |
|---|---|---|
| `void put(unsigned v) { c = v; }` | 1 | no, same code as `n->s.c = 1;` |
| `void put(unsigned v) { c = 0; c = v; }` | 2 | yes, although only one store is left |
| `n->s.c = 0; n->s.c = 1;` written directly | none | no |
| `unsigned put(unsigned v) { c = v; return v; }` | 1 | no |
| `unsigned put(unsigned v) { c = v; return c; }` | 2 | yes |
| `Pair& put(unsigned v) { c = v; return *this; }`, the same as `operator=` | 2 | yes |
| `Pair* p = &n->s; p->c = 1;`, or a reference | a named pointer | yes |

A sentence in 37.2 that points to 71.2 would be enough.

### Section 32.5: two bit changes one after the other
`v = v & ~0x40000000u; v = v | 0x80000000u;` on an object that an outside call has filled:

| written | code |
|---|---|
| through a named pointer, `Bits* p = &b;` | `btr eax,30` / `bts eax,31` |
| directly | `and eax,3FFFFFFFh` / `bts eax,31` |
| in an inline member function, `void` or returning `*this` | the same as directly |

The named pointer behaves as 32.5 says. The member function did not in these tests, although it uses `this` four times, nor with two bit fields instead of the masks. A member function that does
show it would settle this one.

### Section 44.2: a first arm that reads memory
"Points-to operands" are in the list of what is left alone, and that decides the common case:

```cpp
void use(int);
extern int g;
void f(const int* p, int y, int c) { int r; if (c > 3) r = *p; else r = y + 100; use(r); use(r); }
// cmp r8d,3 / jle L2 / mov ebx,[rcx] / jmp L1 / L2: lea ebx,[rdx+100] / L1:
```
- `r = *p` in the first arm: left alone, the jump stays.
- `r = g` in the first arm (a global, a member of a global object, a parameter on the stack, a local whose address was taken): the first arm still moves in front, as if it did not touch memory:
  `mov ebx,[g] / cmp r8d,3 / jg L1 / lea ebx,[rdx+100] / L1:`. By the second bullet of 44.2 the second arm would be expected there.
- `r = g` against `r = 77`: `mov ebx,77 / cmovg ebx,[g]`.

No source was found that shows the second arm moving in front.

## 2. Sections whose behaviour showed in a pair

One ODL entry each, with both sources and both listings. The section is the one the test started from. Some tests are narrower than their section; each entry states only what was measured.

| Section | ODL entry | cl 17.00.61030 x64 |
|---|---|---|
| 6.3, 17 | [L0464](https://odl.hashemlabs.com/claim/L0464) | of two straight-line locals kept across a call, the shorter-lived one gets `rbx`, even if it is used less |
| 6.3 | [L0465](https://odl.hashemlabs.com/claim/L0465) | a local first assigned after an `if` takes `rbx` from a far busier one; assigned before the `if`, it gets `rdi` |
| 9 | [L0462](https://odl.hashemlabs.com/claim/L0462) | locals totalling 128 bytes or less get stack slots by size, smallest lowest; above 128 bytes, by uses per byte |
| 11 | [L0468](https://odl.hashemlabs.com/claim/L0468) | after an earlier `if` that rejoins, a tail copied into both arms of an if/else saves `rbx` later than the same tail written once behind it |
| 12 | [L0469](https://odl.hashemlabs.com/claim/L0469) | a float constant used in both arms of an if/else and again later takes a saved xmm register; used once behind the join it does not |
| 16 | [L0467](https://odl.hashemlabs.com/claim/L0467) | a local set by `?:` and used once after a call is selected after the call; set with `if` it is selected before |
| 18 | [L0466](https://odl.hashemlabs.com/claim/L0466) | subtracting a constant from a `?:` clamp gives `sub r,C`, from a value clamped with `if` it gives `add r,-C` |
| 20 | [L0470](https://odl.hashemlabs.com/claim/L0470) | testing `p && p->f == a \|\| p && p->f == b` through one local drops the second null test; reading the member again keeps it |
| 21 | [L0471](https://odl.hashemlabs.com/claim/L0471) | an inline helper that changes its two int parameters loads the second argument first, like locals declared in reverse order |
| 28.4 | [L0472](https://odl.hashemlabs.com/claim/L0472) | setting bit 31 of a register value is `bts eax,31` when the result is unsigned, `or eax,80000000h` when it is int |
| 29.5 | [L0478](https://odl.hashemlabs.com/claim/L0478) | copying a 24-byte struct of ints takes six 4-byte moves, one of shorts takes three 8-byte moves |
| 29.8 | [L0476](https://odl.hashemlabs.com/claim/L0476) | `p->n->a += f()` loads `p->n` before the call, `int t = f(); p->n->a += t` loads it after |
| 30.6 | [L0474](https://odl.hashemlabs.com/claim/L0474) | a repeated `!= -1` test inside its own guard is removed only if both tests have the same signedness |
| 31.1 | [L0481](https://odl.hashemlabs.com/claim/L0481) | with `/EHsc`, a function with a -2 exception state store is not scheduled: loads and arithmetic stay in statement order |
| 34.0 | [L0475](https://odl.hashemlabs.com/claim/L0475) | with `/EHsc`, a loop in a `try` block with a call that may throw stays top-tested and unoptimized; with the cleanup in a destructor it is rotated |
| 35.2 | [L0473](https://odl.hashemlabs.com/claim/L0473) | a by-value struct parameter of 1, 2, 4 or 8 bytes, even unused, keeps the last call from becoming a `jmp` |
| 36.1 | [L0479](https://odl.hashemlabs.com/claim/L0479) | inline `strlen` starts with `or rax,-1` and falls into its loop, a hand-written `while (s[n])` tests byte 0 first and jumps past |
| 37 | [L0463](https://odl.hashemlabs.com/claim/L0463) | after a call, a constant stored by an inlined setter that returns `*this` stays ahead of two later zero stores; a `void` setter lets it sink below them |
| 39.1 | [L0480](https://odl.hashemlabs.com/claim/L0480) | a local pointer to a member, passed to a call and then used again, adds a callee-saved register that is saved but never used |
| 39.3 | [L0477](https://odl.hashemlabs.com/claim/L0477) | a `bool` function returning a zero test of a memory value does `xor eax,eax` and `cmp [mem],eax`; an `unsigned char` one does `cmp [mem],0` |
| 39.4 | [L0482](https://odl.hashemlabs.com/claim/L0482) | `p = c ? q : 0; if (p)` keeps the `cmov` and a second test, `p = 0; if (c) p = q; if (p)` becomes a single branch on `c` |
| 40.3 | [L0485](https://odl.hashemlabs.com/claim/L0485) | storing the count from the saved old value (`n = i + 1`) gives `lea` and `mov`, `n++` after the element store gives `inc dword ptr [mem]` |
| 44.2 | [L0487](https://odl.hashemlabs.com/claim/L0487) | `if (c) r = x * 3; else r = y + 100;` computes the first value before the test; `r = y + 100; if (c) r = x * 3;` computes the second one first |
| 46.3 | [L0493](https://odl.hashemlabs.com/claim/L0493) | next to a 16-bit store of -1, a -1 stored to an `int` member comes from the same register, an `unsigned` member keeps the immediate |
| 47.1 | [L0486](https://odl.hashemlabs.com/claim/L0486) | with `/fp:fast`, `if (a < b)` and `if (b > a)` compile differently, keeping the side written first; with `/fp:precise` they give the same code |
| 47.3, 50.2.1 | [L0483](https://odl.hashemlabs.com/claim/L0483) | `(x & 31) > 9` on an `int` does the `and` in 32 bits and compares `cl`; an `(unsigned char)` cast around the mask makes the `and` 8-bit and the branch unsigned |
| 50.2.2, 50.2.9 | [L0484](https://odl.hashemlabs.com/claim/L0484) | `(x & 0xffff) == K` compiles to `cmp word ptr [m],K`, the same test on an `unsigned short` value loads K into a register first |
| 51.2.1 | [L0490](https://odl.hashemlabs.com/claim/L0490) | a `for` loop inside `if (n > 0)` tests `n` again at loop entry, inside `if (0 < n)` it does not |
| 53 F5 | [L0491](https://odl.hashemlabs.com/claim/L0491) | with `/fp:fast`, `v = v - K` inside an `if` emits `addss` of -K, `w = v - K` into a second variable emits `subss` of K |
| 53 F7 | [L0489](https://odl.hashemlabs.com/claim/L0489) | a local used once after a call is computed after that call, a member of a two-member struct is computed before it |
| 54 D | [L0488](https://odl.hashemlabs.com/claim/L0488) | neighbouring 16-byte copies alternate `xmm0` and `xmm1`, `_mm_store_ps(d, _mm_load_ps(s))` copies all go through `xmm0` |
| 54 E | [L0492](https://odl.hashemlabs.com/claim/L0492) | assigning a 16-byte aligned struct stores it with `movdqa`, `_mm_store_ps` of `_mm_load_ps` stores it with `movaps` |

Section 9 deserves its own line: about 20 layouts of address-taken locals all came out as the element list, the colours and the 128-byte limit (on sizes rounded up to 16) say.
Four ODL entries were corrected or extended from these notes: [L0332](https://odl.hashemlabs.com/claim/L0332), [L0320](https://odl.hashemlabs.com/claim/L0320),
[L0325](https://odl.hashemlabs.com/claim/L0325) and [L0258](https://odl.hashemlabs.com/claim/L0258).

## 3. Not tried, or not settled

- Sections 55 to 75 were read for section 1 above, but have no entries of their own yet.
- What concerns the reader itself (options, statistics, switches of rules) does not turn into source advice and was not tried.
- Four statements did not show in a few small tests, which is not enough to call them wrong: the cost of crossed blocks in 6.3, the single-return condition in 26.1, the barrier in 31.2 and the
  result variable in 45.
- Float code (53) and aggregates (54) were only sampled.
