# bittyforth

A Forth of the 1970s kind in about 4 K of ROM, for [sysl](https://github.com/sysl-lang/sysl). It
fits in half the ROM fig-Forth needed. The sysl core holds sectorforth's eight primitives and the
inner interpreter. Every other built-in word is Forth, and those words run in place from ROM.

```
$ bittyforth
bittyforth -- Ctrl-D to leave
2 3 + .
5  ok
: square dup * ;
 ok
7 square .
49  ok
: countdown begin dup . 1- dup 0= until drop ;
 ok
5 countdown
5 4 3 2 1  ok
variable total 10 total ! 32 total +! total ?
42  ok
hex 255 . decimal
FF  ok
: fact dup 1 > if dup 1- recurse * then ;
 ok
7 fact .
5040  ok
1 0 /
/0?
foo
foo ?
```

It is built on [sectorforth](https://github.com/cesarblum/sectorforth) by Cesar Blum. sectorforth's
primitives (`@ ! sp@ rp@ 0= + nand exit key emit`), its variables and its bootstrap interpreter are
ported to sysl, and much of `kernel.fs` part one is adapted from sectorforth's examples. sectorforth
is MIT licensed; its notice is in [LICENSE-sectorforth](LICENSE-sectorforth).

## Using it

At the terminal, run this from the repository root:

```
sysl run examples/bittyforth.sysl
sysl run examples/bittyforth.sysl -- file.fs
```

On a board, add the package and link the core alone. It is `@no_alloc` and needs no operating
system:

```
dependencies {
  bittyforth { git = "github.com/sysl-lang/bittyforth", version = "0.1.0" }
}
```

```
import sh.sysl.bittyforth.{IMAGE, Mem, R_KEY, boot, emitted, give_key, run}

var ram: [1024]u8 = [0; 1024]

var m = Mem(IMAGE, ram[..], ram[0..<0])

boot(&m, 80, 32, 32)

loop
    if run(&m) == R_KEY then give_key(&m, u8(uart_getc())) else uart_putc(int(emitted(&m)))
```

`examples/board.sysl` is this program in full. `sysl build-c examples/board.sysl --target
thumb-freestanding` builds it into an archive whose only undefined symbols are `uart_getc`,
`uart_putc`, `memcpy` and `memset`. The machine's RAM is the array you give it, and the input buffer and stack sizes are
`boot`'s arguments.

```
sh/sysl/bittyforth/
    vm.sysl            the inner interpreter, the primitives, the ROM and RAM memory map, boot
    bootstrap.sysl     sectorforth's outer interpreter, ported: builds the image from source
    kernel.fs          every other built-in word, in Forth
    image.sysl         the ROM image, embedded from image.bin
    host/__posix__/    building the image, the census of its bytes, a machine fed line by line
examples/
    bittyforth.sysl    the terminal program, through sysl-lang/repl
    board.sysl         the same machine on a board, over a UART
docs/design.md         the memory map, the token encoding, the primitives, what fig-Forth words are left out
```

## Sizes

| | bytes |
|---|---|
| ROM image: the built-in words' headers, bodies and token table, and 50 bytes of RAM's initial contents | 3155 |
| core code (`build-c --target thumb-freestanding -Oz`) | 1194 |
| **ROM in all** | **4349** (fig-Forth: about 8 K) |
| copied from ROM to RAM at boot | 50 |
| RAM in the board example: variables 50, input buffer 80, two 32-cell stacks 128, user dictionary 766 | 1024 |

Each built-in word is called by a one-byte token. On this word set that is 927 bytes smaller than
two-byte addresses (`bittyforth --census` shows the count, and `docs/design.md` explains it).

To rebuild the image after changing `kernel.fs`:

```
sysl run examples/bittyforth.sysl -- --image sh/sysl/bittyforth/image.bin
```

## License

[ISC](LICENSE). The parts adapted from sectorforth are also under [its MIT license](LICENSE-sectorforth).
