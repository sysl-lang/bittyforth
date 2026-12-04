# bittyforth's design

bittyforth is a Forth of the 1970s kind that fits in about 4 K of ROM: the sysl core plus the image
of its built-in words. Memory is the only thing it optimises; speed does not matter.

**Where it comes from.** The primitive set and the shape of the bootstrap come from
[sectorforth](https://github.com/cesarblum/sectorforth) by Cesar Blum (MIT; the notice is in
`LICENSE-sectorforth`). The primitives are sectorforth's eight plus `key` and `emit`, with its
variables. The bootstrap is an outer interpreter that knows `:` and `;` and is just enough to
compile the first Forth. Some of `kernel.fs`'s early words are adapted from sectorforth's examples.

**Where it differs.** It is not a straight port:

- it is written in sysl, so it runs on any target sysl builds for;
- it is token-threaded, with one-byte tokens, chosen by measurement (below);
- the built-in words are a ROM image that runs in place, and only 50 bytes are copied to RAM at boot;
- the caller sizes the RAM, the input buffer and both stacks;
- 138 Forth words are built on the ten primitives, including a whole outer interpreter in Forth;
- the bootstrap runs only on the host, and it parses decimal numbers, which sectorforth's does not;
- it takes 4294 bytes of ROM in all.

## The two parts

- **The core** (`sh.sysl.bittyforth`, `vm.sysl`, `bootstrap.sysl`, `image.sysl`). It is `@no_alloc`
  and declares no capability. All of its state is in the caller's RAM array, and the built-in words
  are a read-only byte array. `run` returns whenever the machine wants a key or has a byte to show,
  so the core needs no callbacks, closures or traits. The hot path uses only `u8` and `u16`, and the
  dispatch is a single `match` over the token byte.
- **The host side** (`sh.sysl.bittyforth.host`, under `__posix__`). It builds the ROM image from
  `kernel.fs`, takes the census below, and feeds a machine one line at a time for the terminal
  program (`examples/bittyforth.sysl`, through `sysl-lang/repl`) and the tests.

## The memory map

There is one 16-bit address space:

| addresses | what | where it lives |
|---|---|---|
| `0x0000`–`0x7FFF` | the ROM image | a `[]const u8`: `IMAGE`, embedded from `image.bin` |
| `0x8000` up | the RAM | the caller's `[]u8`, up to 32766 bytes |

A read outside both regions gives zero. A write to the ROM, or outside the RAM, is dropped, so no
Forth program can reach outside the machine.

**The RAM**, from `0x8000` up:

| offset | contents |
|---|---|
| 0–41 | the machine's 21 cells: `ip sp rp state >in here latest key out ntok tbl tib #tib s0 r0 tibn`, a 4-byte thunk, `kt ktbl rhere` |
| 42–49 | the built-in words' own variables: `base`, `xbuf` (4 bytes, used by `execute`), `'quit` |
| 50… | the user's dictionary, growing up |
| …`tbl` | the user's token table, growing down to meet the dictionary |
| `tib` | the terminal input buffer (`tibn` bytes) |
| `s0` | the data stack, growing down from `s0` |
| `r0` | the return stack, growing down from `r0`, which is the end of the RAM |

The caller chooses the RAM size, the input buffer size and the depth of each stack when it calls
`boot`. They are constants in the caller's own program.

**The ROM image** is laid out as follows:

| offset | contents |
|---|---|
| 0 | the entry word's token (`quit`) |
| 2 | `ktbl`: the address of the ROM token table |
| 4, 6 | the address and length of the RAM's first bytes |
| 8… | the built-in dictionary, then the ROM token table, then the 50 bytes copied to RAM |

**At boot, only those 50 bytes are copied from ROM to RAM.** They are the machine's variables and
the built-in words' own. The dictionary and the token table stay in ROM.

**A header** is a 2-byte link, a flags-and-length byte (`0x80` immediate, `0x40` hidden, the length
in the low 5 bits), the name, and a 1-byte token. The body follows the header.

## The token encoding

A definition's body is a run of 1-byte tokens:

| token | is |
|---|---|
| 0–14 | the primitives: `exit @ ! sp@ rp@ 0= + nand key emit tib state >in here latest` |
| 15–17 | the bootstrap: `:`, `;`, and its interpreter loop (no header) |
| 18–254 | a definition. Its body's address is in a table cell: the ROM table for the built-in words (`ktbl + 2(t − 18)`), and the RAM table for the user's (`tbl − 2(t − kt + 1)`) |
| 255 | an escape: the next two bytes are the body's address. It is used once the tokens run out |

Inline data is little-endian: a literal or a branch offset after `lit`, `?branch`, `branch` or
`(loop)` is 2 bytes, and a string after `(.")` is a count followed by its bytes.

**The choice was made by measuring the real word set** (`bittyforth --census`). The image holds 155
headers: 17 primitives and 138 definitions. Their bodies make 1286 references: 440 to primitives
and 846 to definitions. They also hold 133 inline cells and 28 bytes of strings.

| encoding | ROM image |
|---|---|
| **1-byte tokens through a table, with an escape (chosen)** | **3100** |
| primitives in 1 byte, definitions as 2-byte addresses | 3532 |
| 2-byte addresses throughout (sectorforth's direct threading) | 3972 |

The table costs 2 bytes for each definition (276 bytes). The header's token byte costs another 138.
In return, every one of the 846 calls saves a byte. With so few real primitives, about two
references in three are calls to definitions, so 1-byte tokens win by 872 bytes over 2-byte
addresses.

## The primitives, and why each cannot be Forth

This is sectorforth's set (its eight, `key`, `emit` and its variables), with nothing added.

| primitive | why it cannot be Forth |
|---|---|
| `@` `!` | the only way to touch memory |
| `sp@` `rp@` | the only way Forth can see its stacks; `dup`, `drop`, `swap`, `>r`, `r>`, `i` and the rest are built on them |
| `0=` | the only way to turn a value into a flag; a branch needs a flag, so a flag cannot come from a branch |
| `+` | the only operation that carries between bits; `nand` cannot move a bit to its neighbour |
| `nand` | the only bitwise operation; `+` cannot clear a bit |
| `exit` | returning needs the inner interpreter; a Forth `exit` would itself need to return |
| `key` `emit` | the only way to reach the world outside the machine |
| `tib` `state` `>in` `here` `latest` | sectorforth's variables. **These could be Forth**: `-1` can be built from any stack value (`dup dup nand dup dup nand nand`), and any address from that by arithmetic. As Forth words they would cost about 6 bytes of image each, against about 8 bytes of thumb code each as one shared case in sysl. That is roughly even, so they are kept as sectorforth has them. The rest of the machine's variables are constants in `kernel.fs` (`: ntok 32786 ;`). |

`lit`, `branch`, `?branch`, `>r`, `r>`, `execute` and the loop words are all Forth, as in
sectorforth's examples. They work by reading and rewriting the return stack through `rp@`.

### The bootstrap: what has to exist before Forth can run

Sectorforth's assembly also holds an outer interpreter. bittyforth ports it to sysl as
`bootstrap.sysl`. It reads a line, parses a word, finds it, and either runs or compiles it. It has
`:` and `;`. Unlike sectorforth's, it also reads decimal numbers. In interpretation state it pushes
a number. Once `lit` is defined, it compiles a number as `lit` followed by the cell. Before that, a
number inside a definition is an unknown word.

| piece | why it cannot be Forth yet |
|---|---|
| line reading and word parsing (`token`) | until it exists, nothing can read Forth source |
| dictionary search (`find`) | a word cannot be found by a word not yet defined |
| decimal numbers | the Forth `number?` needs `*`, `base` and the control words, which are themselves written with numbers |
| `:` and `;` | the first definitions need something to define them |
| the interpret loop | something has to run the first definitions |

`kernel.fs` part one is compiled by this bootstrap. Only the four words before `lit` (`dup -1 1 2`)
build their values sectorforth's way, from `dup dup nand`. Everything after them is written with
plain numbers. Part one ends by defining a whole outer interpreter in Forth (`name`, `find`, `number?`,
`interpret`, `quit`, and Forth versions of `:` and `;`). Then it starts `quit`, which reads part two
with numbers and never returns. **From then on the sysl bootstrap is never used again.** The ROM
image starts at `quit`, so a machine booted from it never reaches the bootstrap. The three bootstrap
tokens make `run` return `R_BOOT` instead of being run inside it, so a program that only boots an
image does not link any of the bootstrap. Measured with `sysl build-c --target thumb-freestanding
-Oz`:

| core | thumb code |
|---|---|
| booting from the image (`examples/board.sysl`) | 1194 |
| also building from source on the board (`cold` + `run_bootstrap`) | 2870 |

So the bootstrap is 1676 bytes of code, number parsing included, and the ROM build already leaves
it out. Parsing numbers there therefore costs no ROM. Without it, part one would build every
constant from `-1` (`lit [ 8 2* 2* , ]` for 32). Measured on the whole kernel, that version's image
is 55 bytes larger (3155) and harder to read. The Forth outer interpreter has to exist anyway,
because the machine booted from ROM has no other.

## The Forth words

There are 138 definitions in `kernel.fs`. Two names are defined twice: the sectorforth-style `[']`
and a compile-only `."` in part one, and the standard immediate ones at the end. `:` and `;` are
also Forth versions of the bootstrap primitives.

- **Stack:** `dup drop swap over nip rot 2dup 2drop ?dup pick depth .s >r r> r@ sp!`
- **Arithmetic and logic:** `+ - * / mod /mod u/mod negate abs 1+ 1- 2* max min invert and or xor`
- **Comparison:** `= < > u< u> 0<` (`0=` is a primitive)
- **Memory:** `c@ c! +! ? , c, allot cmove count`
- **Defining:** `: ; create variable constant immediate recurse literal [ ] ' ['] execute compile,`
- **Control:** `if else then begin until again while repeat do loop i j leave`
- **Text:** `type cr space spaces bl ." . u. words hex decimal base ( \`
- **The outer interpreter:** `quit query accept interpret name parse find number? digit header`
- **Internals, visible as in fig-Forth:** `lit branch ?branch (do) (loop) (.") >rexit source? ch +in
  same name= >xt immediate? entry hide reveal undefined abort ?stack ?full ram, rhere ntok tbl kt s0
  r0 tibn #tib xbuf 'quit`
- **Constant words:** `-1 0 1 2 255`, plus `bl` above. A constant word costs its header, body and
  table cell, about 11–16 bytes, and saves 2 bytes at each use over a 3-byte `lit` cell. So a
  constant is a word only where it is used often enough to pay: `0` 16 times, `1` 11, `2` 25 and
  `255` 9. `-1` (4 uses) stays because `1` and `lit` are built from it before numbers can be
  compiled. `bl` (4 uses) stays because it is a fig-Forth word. Any other number is a literal.

Names are lower case, as sectorforth's are, and are matched exactly. `here` is the dictionary
pointer's variable, as it is in sectorforth (fig-Forth's `DP`), so `here @` is fig-Forth's `HERE`.

**Faults** print a short message, empty both stacks and return to `quit`:

| fault | message |
|---|---|
| an undefined word | the word, then ` ?` |
| stack underflow or overflow | `stack?` |
| division by zero | `/0?` |
| a full dictionary | `full` |

The stacks are checked after each word, as in fig-Forth's `?STACK`. The interpreter needs about
twelve data-stack cells of its own below the user's, so overflow is reported twelve cells before
the stack's end. `allot` and every header check that there is room before writing. They keep one
input buffer's worth of space in reserve, because nothing compiled from a single line can be bigger
than that.

## What is left out of fig-Forth, and why

| left out | why |
|---|---|
| `<BUILDS DOES>` | a `create`d word's body is `lit addr exit`, which leaves no room to patch in a `does>` address. Nothing in the system needs it |
| vocabularies (`VOCABULARY DEFINITIONS FORTH CONTEXT CURRENT`) | there is one word list; a second would need a search order in RAM |
| `FORGET` | it would have to unwind the RAM token table and `ntok` as well; nothing needs it |
| double numbers (`D+ D. UM* M/ S->D */ */MOD`) | 16-bit cells only; `u/mod` covers number output |
| pictured output (`<# # #S #> HOLD SIGN`) | `u.` prints its digits from the stack, with no buffer |
| `+LOOP` | `do loop` with `leave` covers the system's own needs |
| disk words (`BLOCK BUFFER LOAD LIST FLUSH` and the editor) | there is no disk; source arrives as keys |
| `ERROR MESSAGE WARNING` | four fixed short messages are enough |
| user variables, `?TERMINAL` | there is one task, and `key` waits |
| `MOVE FILL ERASE BLANKS` | `cmove` is the one copy the system needs |
| header words (`TRAVERSE NFA LFA CFA PFA -FIND ENCLOSE WORD EXPECT ID. VLIST`) | replaced by `>xt find name parse accept words` |
| `[COMPILE] COMPILE ;CODE` and the assembler | there is no machine code; `[']` with `compile,` does what `COMPILE` did |
| `BYE` | the host ends the session (Ctrl-D, or the end of the input) |
| echo and backspace in `accept` | the line editor in front of the machine (`sysl-lang/repl`, on a host or a board) does both |

## Sizes

| | bytes |
|---|---|
| ROM image (`image.bin`) | 3100: headers 1186, bodies 1580, ROM token table 276, RAM's first bytes 50, image header 8 |
| core code, thumb, `-Oz` (`examples/board.sysl`, including the compiler's runtime helpers) | 1194 |
| **ROM in all** | **4294**, against about 8 K for fig-Forth |
| RAM, the board example | 1024: variables 50, input buffer 80, data stack 64, return stack 64, user dictionary and token table 766 |

The smallest RAM the tests run is 512 bytes, which leaves 254 bytes for user definitions (80 of them
held in reserve).

**What dominates the core:** the run loop with its dispatch (704 bytes) and the memory decode.
`rd8` and `wr8` each check for ROM, the image being built, or RAM, plus bounds; with `rd`, `wr`,
`push`, `pop` and `rpush` they come to about 270 bytes. On an 8-bit target the decode is a
comparison of the high byte, and the stack operations are a pointer in zero page.

**Promoting hot words to sysl.** The sixteen hottest Forth words (`dup drop swap over >r r> r@ rot
- invert and or c@ c! 0< u<`) take 250 bytes of ROM, counting headers, bodies and table cells. As
primitives they would keep their headers, about 100 bytes, and save the bodies and table cells,
about 150 bytes. Each would add a case to the dispatch at about 30 bytes of thumb, so about 480
bytes. **The total would grow by about 330 bytes.** Promotion buys only speed, which is not a goal,
so nothing is promoted.

## Building the image

```
sysl run examples/bittyforth.sysl -- --image sh/sysl/bittyforth/image.bin
```

This boots an empty machine with `cold` and feeds it `kernel.fs`, which must answer nothing but
` ok`. It then writes the image with `image`. A test checks that the committed `image.bin` is what
the bootstrap builds from today's `kernel.fs`.
