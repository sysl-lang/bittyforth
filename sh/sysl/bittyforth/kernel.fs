: dup sp@ @ ;
: -1 dup dup nand dup dup nand nand ;
: 1 -1 dup + dup nand ;
: 2 1 1 + ;
: lit rp@ @ dup 2 + rp@ ! @ ;
: 0 0 ;
: invert dup nand ;
: and nand invert ;
: negate invert 1 + ;
: - negate + ;
: drop dup - + ;
: over sp@ 2 + @ ;
: swap over over sp@ 6 + ! sp@ 2 + ! ;
: 2* dup + ;
: or invert swap invert and invert ;
: immediate latest @ 2 + dup @ 128 or swap ! ;
: #tib 32792 ;
: \ #tib @ >in ! ; immediate

\ bittyforth's built-in words, compiled into its ROM image.
\
\ Part one is read by the bootstrap interpreter, sectorforth's with decimal
\ numbers added: it compiles one after `lit` once `lit` exists, so only the
\ words before `lit` build their constants from `-1`. It ends by
\ starting `quit`, the outer interpreter written here in Forth, which reads
\ part two with numbers. Nothing here writes to its own body: a built-in
\ word's variable is a cell in RAM, handed out by `ram,`.
\
\ Much of part one is sectorforth's own examples/01-helloworld.f, by Cesar
\ Blum, MIT licensed, adapted to one-byte tokens.

: nip swap drop ;
: 2dup over over ;
: 2drop drop drop ;
: = - 0= ;
: , here @ ! here @ 2 + here ! ;
: [ 0 state ! ; immediate
: ] 1 state ! ;

\ The return stack: `>r` puts x where its own return address was and
\ returns through `>rexit`; `r>` returns twice, through its own `exit`.
: >rexit rp@ ! ;
: >r rp@ @ swap rp@ ! >rexit ;
: r> rp@ 2 + @ rp@ @ rp@ 2 + ! lit [ here @ 4 + , ] rp@ ! ;
: r@ rp@ 2 + @ ;
: rot >r swap r> swap ;

\ Bytes, little end first, and the token after `[']` read as data.
: 255 255 ;
: c@ @ 255 and ;
: c! dup @ 255 invert and rot 255 and or swap ! ;
: c, here @ c! here @ 1 + here ! ;
: ['] rp@ @ dup 1 + rp@ ! c@ ;

\ Branches: the cell after the token is an offset from that cell.
: ?branch 0= rp@ @ @ 2 - and rp@ @ + 2 + rp@ ! ;
: branch rp@ @ dup @ + rp@ ! ;
: if ['] ?branch c, here @ 0 , ; immediate
: then dup here @ swap - swap ! ; immediate
: else ['] branch c, here @ 0 , swap dup here @ swap - swap ! ; immediate
: begin here @ ; immediate
: while ['] ?branch c, here @ 0 , ; immediate
: repeat swap ['] branch c, here @ - , dup here @ swap - swap ! ; immediate
: until ['] ?branch c, here @ - , ; immediate
: again ['] branch c, here @ - , ; immediate

\ Arithmetic and comparison.
: 1+ 1 + ;
: 1- 1 - ;
: xor 2dup or >r and invert r> and ;
: 0< 32768 and 0= 0= ;
: u< 2dup xor 0< if nip 0< else - 0< then ;
: < 2dup xor 0< if drop 0< else - 0< then ;
: u> swap u< ;
: > swap < ;
: ?dup dup if dup then ;
: +! dup @ rot + swap ! ;
: pick 1+ 2* sp@ + @ ;

\ The machine's variables, at their RAM addresses, and the built-in words'
\ own, in RAM.
: sp! 32770 ! ;
: ntok 32786 ;
: tbl 32788 ;
: s0 32794 ;
: r0 32796 ;
: tibn 32798 ;
: kt 32804 ;
: rhere 32808 ;
: ram, rhere @ dup 2 + rhere ! ;
: base lit [ ram, dup 10 swap ! , ] ;
: xbuf lit [ ram, ram, drop , ] ;
: 'quit lit [ ram, , ] ;

\ Text.
: bl 32 ;
: count dup 1+ swap c@ ;
: type begin dup while over c@ emit 1- swap 1+ swap repeat 2drop ;
: cmove begin dup while >r over c@ over c! 1+ swap 1+ swap r> 1- repeat drop 2drop ;
: cr 10 emit ;
: space bl emit ;

\ Parsing the input buffer.
: source? >in @ #tib @ u< ;
: ch tib >in @ + c@ ;
: +in 1 >in +! ;
: name begin source? ch bl 1+ u< and while +in repeat
  tib >in @ + begin source? ch bl u> and while +in repeat tib >in @ + over - ;
: parse >r tib >in @ + begin source? ch r@ = 0= and while +in repeat
  r> drop tib >in @ + over - source? if +in then ;

\ The dictionary.
: same begin dup while >r over c@ over c@ = 0= if r> drop 2drop 0 exit then
  1+ swap 1+ r> 1- repeat drop 2drop -1 ;
: name= 2 + count 127 and rot over = if same else 2drop drop 0 then ;
: find latest @ begin dup while >r 2dup r@ name= if r> exit then r> @ repeat ;
: >xt 2 + count 31 and + dup c@ dup 255 = if drop 1+ else nip then ;
: immediate? 2 + c@ 128 and ;
: execute dup 255 u< if xbuf 2 + c! xbuf 2 + else xbuf 1+ ! 255 xbuf c! xbuf then >r ;
: compile, dup 255 u< if c, else 255 c, , then ;
: entry kt @ - 1+ 2* tbl @ swap - ;

\ Numbers.
: * 0 16 begin >r 2* over 0< if 2 pick + then swap 2* swap
  r> 1- dup 0= until drop nip nip ;
: digit dup 96 u> if bl - then 48 - dup 9 u> if 7 - dup 10 u< or then
  dup base @ u< ;
: number? 2dup over c@ 45 = dup >r if 1- swap 1+ swap then
  dup 0= if r> drop 2drop 0 exit then 0 swap
  begin dup while >r over c@ digit 0= if r> 2drop 2drop r> drop 0 exit then
  swap base @ * + swap 1+ swap r> 1- repeat drop nip nip nip r> if negate then -1 ;

\ The outer interpreter, and its faults.
: (.") r> count 2dup + >r type ;
: ." ['] (.") c, +in 34 parse dup c, here @ swap dup >r cmove
  r> here +! ; immediate
: abort s0 @ sp! 'quit @ execute ;
: undefined type ."  ?" cr abort ;
\ The interpreter's own words need about twelve cells below the user's, so
\ the stack counts as overflowed twelve cells before its end.
: ?stack sp@ tib tibn @ + 24 + dup >r - s0 @ r> - u>
  if ." stack?" cr abort then ;
: ?full here @ tibn @ + ntok @ entry u> if ." full" cr abort then ;
: interpret begin name dup while find ?dup
  if nip nip dup >xt swap immediate? state @ 0= or if execute else compile, then
  else number? if state @ if ['] lit c, , then else undefined then then
  ?stack ?full repeat 2drop ;
: accept over + over begin key dup 10 = over 13 =
  or 0= while >r 2dup swap u< if r@ over c! 1+ then r> drop repeat drop nip swap - ;
: query tib tibn @ accept #tib ! 0 >in ! ;
: quit r0 @ 32772 ! 0 state ! begin query interpret
  state @ 0= if ."  ok" cr then again ;

\ Defining words.
: header ?full here @ latest @ , latest ! dup c, here @ swap dup >r cmove r> here +!
  ntok @ dup 255 u< if dup c, here @ swap entry ! 1 ntok +! else c, then ;
: hide latest @ 2 + dup c@ 64 or swap c! ;
: reveal latest @ 2 + dup c@ -65 and swap c! ;
: : name header hide 1 state ! ;
: ; ['] exit c, reveal 0 state ! ; immediate
: ' name find ?dup 0= if undefined then nip nip >xt ;
' quit 'quit !
quit
\ Part two: read by `quit`, which knows numbers.
: ( 41 parse 2drop ; immediate
: literal ['] lit c, , ; immediate
: recurse latest @ >xt compile, ; immediate
: create name header ['] lit c, here @ 3 + , ['] exit c, ;
: allot dup here @ + tibn @ + ntok @ entry u> if drop ." full" cr abort then
  here +! ;
: variable create 0 , ;
: constant name header ['] lit c, , ['] exit c, ;

\ Counted loops: the limit and the index on the return stack, index on top.
: (do) r> rot rot swap >r >r >r ;
: (loop) r> r> 1+ dup r@ < if >r dup @ + >r else drop r> drop 2 + >r then ;
: do ['] (do) c, here @ ; immediate
: loop ['] (loop) c, here @ - , ; immediate
: i rp@ 2 + @ ;
: j rp@ 6 + @ ;
: leave r> r> drop r@ >r >r ;

\ Division: restoring, one quotient bit a step, with the bit shifted out
\ of the remainder kept so that any divisor works.
: u/mod 0 rot 16 begin >r dup 0< >r 2* swap dup 0< swap 2* r> -
  dup 4 pick u< 0= rot or if >r 1+ r> 2 pick - then swap
  r> 1- dup 0= until drop rot drop ;
: abs dup 0< if negate then ;
: /mod dup 0= if ." /0?" cr abort then over >r 2dup xor >r abs swap abs swap
  u/mod r> 0< if negate then swap r> 0< if negate then swap ;
: / /mod nip ;
: mod /mod drop ;
: max 2dup < if swap then drop ;
: min 2dup > if swap then drop ;

\ Output.
: u. -1 swap begin base @ u/mod dup 0= until drop
  begin dup 0< 0= while dup 9 > if 7 + then 48 + emit repeat drop space ;
: . dup 0< if 45 emit negate then u. ;
: ? @ . ;
: .s sp@ s0 @ begin 2 - 2dup swap u< 0= while dup @ . repeat 2drop ;
: depth s0 @ sp@ - 2 u/mod nip 1- ;
: spaces begin dup 0 > while space 1- repeat drop ;
: hex 16 base ! ;
: decimal 10 base ! ;
: words latest @ begin ?dup while dup 2 + count 31 and type space @ repeat ;
: ." state @ if [ ' ." compile, ] else +in 34 parse type then ; immediate
: ['] ' ['] lit c, , ; immediate
