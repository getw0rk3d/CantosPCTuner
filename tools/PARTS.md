# The parts list (assets/parts.json)

**This PC → What can I upgrade?** gets every product, chipset and speed number from [`assets/parts.json`](../assets/parts.json). The file is built into the program, and the program also reads the newest copy from this repository's `main` branch each time somebody checks. So a change pushed to `main` reaches everyone at their next check, without a new version. Nothing about anyone's PC is sent for it.

## Change it

1. Edit `assets/parts.json` and set `date` to today (`2026-12-22`). A list older than the one built into the program isn't used.
2. Run the self-test (see [TESTING.md](../TESTING.md)). Checks 113 to 125 read the whole file, look for a line that was left out or a part that fits nothing, go through the advice for a thousand made-up PCs, and make sure that **Check a part I found** reads every name in it.
3. Push it to `main`.

A mistake can't break the program: a line it doesn't understand is left out, and a file that isn't a whole list is refused, so people keep the last good one.

**Check facts before you add them.** Take sockets, sizes, watts and the recommended power supply from the maker's own page. Products come and go: look whether shops still sell it.

## What's in it

Texts are at most 60 characters, on one line, without web addresses. Dates are `YYYY-MM-DD`. `since` is the day it went on sale: for half a year the program says **New on the market**.

| Part | Fields |
| --- | --- |
| `notes` | A sentence about the market or a socket, in English (`en`) and Spanish (`es`), up to 300 characters. The keys in use are `memory`, `ssd` and a socket's name. |
| `boards` | One per chipset. `n` chipset, `s` socket, `fits` the generations it takes (`*` behind one: only after a BIOS update), `ddr` kinds of memory, `m2` PCIe version of the fastest M.2 slot (0: none), `stick` most GB per memory stick, `w` most watts (the processor's TDP) it should get. |
| `cpus` | Processors to offer. `n` name as Windows writes it, `s` socket, `g` generation (as in `fits`), `p` fast cores, `e` small cores, `t` threads, `w` watts (TDP), `core` speed of one core, `x3d` extra cache for games, `used` no longer made, `use` what it's best for. |
| `gpus` | Graphics cards, also old ones, so the program knows what's in a PC. `n` name, `i` speed in games, `w` watts, `gb` its own memory, `psu` the maker's recommended power supply. Only a card with `buy` is offered: `value`, `games` (expensive ones) or `small` (low cards for small cases). `pin16` has the small new power plug, `slot` needs no plug, `x8` uses half the slot, `rebar` needs Resizable BAR. |
| `memory`, `ssds`, `hdds`, `psus`, `wifi` | Products to offer. In `psus`, `{0}` in the name is the number of watts. `was` in `ssds` is the name it had before. |
| `bundles` | A board with a processor: `board`, `cpu` (a name from `cpus`), `ddr`, and `use` (`value` for everyone, `games` or `work`). |
| `cooler` | The cooler to suggest, and its height in `mm`. |

**The speed numbers are rough ones of our own**, only good enough to say "about twice as fast". For `gpus`, an RTX 3060 is 100. For `cpus`, `core` is 100 for a Core i5-8500 or a Ryzen 5 3600. Compare a new part with one that's already in the list, using a few independent reviews, and round. Don't copy anyone's table.

## Worth a look every month or two

- New graphics cards, processors and sockets.
- Products that shops no longer sell: take away `buy`, or the line. Keep old cards without `buy`, so PCs that have them are still understood.
- The sentences in `notes`: prices and plans change.
