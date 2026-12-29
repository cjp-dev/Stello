### Match: `v70` (B) against `neural-reversi` (A), 600 games

| | A | B |
|---|---|---|
| Settings | neural-reversi 6.4.0 (native Rust, GTP), 2000 ms/move, 8 threads, hash 32 MiB, no book, bin SHA-256 A5C3637A26AD, eval SHA-256 BFC7E581500B/AF43393D3C0B | Stello, 2000 ms/move, 8 threads, hash bits 19, no book, evaluation embedded |
| Eval SHA-256 | `BFC7E581500BC20D/AF43393D3C0B9213` | `embedded` |
| Large memory pages | — | yes |
| Points | 351.5 | **248.5** (41.4 %) |
| Wins / draws / losses | +253 =197 −150 | +150 =197 −253 |
| Midgame depth (average) | 0.00 | 32.51 |
| First solve (empty squares, average) | 0.0 | 28.7 |
| Nodes per second | 0.00M | 395.30M |
| Thinking time per game | 17.7 s | 18.4 s |
| Time per searched move (average / longest) | 752 / 1917 ms | 822 / 2010 ms |

B scored **41.4 %** (95 % interval 39.3 % to 43.5 %), Elo **-60** (-75 to -45), likelihood of superiority 0.0 %; discs per game -0.6 ± 0.1. Wall time 2h 41m.
Pair-disc sum (300 pairs): B +32 =133 −135 (**32.8 %**, 95 % interval 29.1 % to 36.6 %), Elo **-124**.
A is stronger.

Provenance: starts=`starts-v6.txt` (SHA-256 `0A67360AA392D05D6A2C000EDDFC1BDA53384ED35454D86400C46B8EE10D4C3D`), engine DLL SHA-256 `5164318BB00DCE7929DA932FFB3E3EB0FF996D96C9163C62A083104A2C1ED6BF`.