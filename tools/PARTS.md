# The parts list (assets/parts.json) and the games list (assets/games.json)

**This PC → What can I upgrade?** gets every product, chipset and speed number from [`assets/parts.json`](../assets/parts.json). The file is built into the program, and the program also reads the newest copy from this repository's `main` branch each time somebody checks. So a change pushed to `main` reaches everyone at their next check, without a new version. Nothing about anyone's PC is sent for it.

## Change it

1. Edit `assets/parts.json` and set `date` to today (`2026-12-22`). A list older than the one built into the program isn't used.
2. Run the self-test (see [TESTING.md](../TESTING.md)). Checks 113 to 125, 135 to 137, 148 to 158 and 242 read the whole file, look for a line that was left out or a part that fits nothing, go through the advice for a thousand made-up PCs, and make sure that **Check a part I found** reads every name in it.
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
| `older` | Cards from before 2014, only so old PCs are understood: `n` and `i`. They're kept apart because version 2.8.0 would mix up names like Radeon 580 and GTX 580. |
| `prices` | The day the prices were looked up. After 120 days the program says they may have changed a lot, after a year it shows none. |
| `usd` | What it costs new in US shops, in whole dollars: `[from]` or `[from, to]`. In `ssds`, `hdds` and `psus` one for each size, like `{ "1000": [120, 150] }`. Leave it out when you don't know. |
| `used` | In `gpus`: what a used one goes for, `[from, to]`. |
| `kits`, `screens` | Prices of memory (`ddr`, `form`, `gb` in all) and of screens (`h` lines, `hz`). |
| `supplies` | Power supplies people have, so **Fill in my parts** knows them: `n` (`{0}` is the number of watts), `by` brand, `find`, `w` the sizes it was sold in, `eff` the 80 PLUS badge (`none` without one), `atx`, `plug` it has the cable for new graphics cards (12V-2x6), `mod` cables that come off (`full`, `semi`, `no`), `years` of warranty, `sfx` small size, `newer` a later edition of the same name can do more, `warn` a recall, in English and Spanish. |
| `makers` | More brands of power supplies, only so the name is understood. |
| `coolers` | Processor coolers: `n`, `find`, `kind` (`box`, `tower` or `water`), height in `mm`. One with `usd` is also offered. |
| `cases` | Cases: `n`, `find`, `card` the longest graphics card and `cooler` the tallest cooler in mm. One with `usd` is also used in **Plan a new PC**. |
| `chips`, `mains` | More processors and motherboards that are sold, for **Try parts together**, **Compare parts** and **Plan a new PC**. `chips` is like `cpus`; `mains` has `n`, `chip` (a name from `boards`), `ddr` and `usd`. They're apart because older versions would offer them everywhere. |
| `windows` | What a Windows license costs. |
| `monitors` | Exact screens for **Pick a screen**, **Compare parts** and pasted ads: `n`, `find`, size in `inch`, `w` and `h` in dots, `hz`, `panel` (`IPS`, `VA`, `OLED`…), `usd`. `curve`: it is curved. `usbc`: it charges a laptop by USB-C. |
| `notebooks` | Exact laptops under each kind of `laptops`: `n`, `find`, `kind` (a name from `laptops`), `cpu` and `gpu` in words, `ram`, `ssd`, `inch`, `w`, `h`, `hz`, `panel`, `usd`. `used`: it is bought used or refurbished. |
| `laptops` | What should be in a laptop at a price, for **Pick a laptop**: `n`, `usd`, `use` what it's for, `cpu` and `gpu` in words, `core`, `p`, `e`, `t` as in `cpus`, `ram`, `ssd`, `inch`, `kg`, `eg` models as examples, `buy` the words to search for, and `say` a sentence in English and Spanish. `used` and `mac` mark those. |

**`find`** says which words belong to a part. Patterns are joined with ` / `, and all words of one of them have to be there: `RM{0}x` finds "Corsair RM850x" and "rm 850x". The longest pattern that fits wins, so give a special edition a longer one than the normal one. A pattern that starts with `=` only counts where nothing but that kind of part is typed.

A new kind of line goes into a table of its own, because older versions read this file too and leave out tables they don't know.

**The speed numbers are rough ones of our own**, only good enough to say "about twice as fast". For `gpus`, an RTX 3060 is 100. For `cpus`, `core` is 100 for a Core i5-8500 or a Ryzen 5 3600. Compare a new part with one that's already in the list, using a few independent reviews, and round. Don't copy anyone's table.

## Worth a look every month or two

- New graphics cards, processors and sockets.
- Products that shops no longer sell: take away `buy`, or the line. Keep old cards without `buy`, so PCs that have them are still understood.
- The sentences in `notes`: prices and plans change.
- **Prices.** Look at two or three shops for a normal offer, not the cheapest one of the week, and round to about 10 dollars. Then set `prices` to that day. People who turned on the alert are told when something on their shopping list got at least a tenth cheaper, so change a price only when it really did.

## The games list

**Will my games run?** gets what a game needs from [`assets/games.json`](../assets/games.json), in the same way: it's built in, and the newest one is read from `main`.

| Field | What it is |
| --- | --- |
| `n`, `also` | The game's name, and other names people use, with ` / ` between them. |
| `id` | Its number on Steam, when it's sold there. |
| `gb`, `ssd`, `rays`, `secure` | The space it takes; `true` when it has to be on an SSD, needs a card with ray tracing, or needs Secure Boot. |
| `min`, `rec` | What the maker asks for at least, and recommends: `gpu` and `cpu` (names the parts list knows, ` / ` between them), `ram` and `vram` in GB, `cores` when no processor is named, `h` when it's meant for a sharper screen than full HD (1440 or 2160). |

**Will this game start here?** reads the table `guards` in the same file. It's a table of its own, so versions before 3.2 leave it out.

| Field | What it is |
| --- | --- |
| `n`, `also` | The game's name, and other names people use. |
| `must` | What has to be on: `boot` (Secure Boot), `tpm` (TPM 2.0), `win11`, `hvci` (Memory integrity), `iommu`, with spaces between them. |
| `able` | What the PC has to be able to do, on or off. |
| `may` | What it asks for on some PCs only. |
| `when` | Who is asked: `online`, `ranked`, `top`, `cups`, `secure` or `platform`. Nothing means everybody. |
| `url` | The maker's own page about it. |

Only what the maker says itself goes in. They change it now and then, so look at the pages every few months.

Take the numbers from the maker's page or the game's page on Steam, and leave out what isn't there. **Ask Steam** in the program does the reading: its answers are kept in `mygames.json` in `%LOCALAPPDATA%\CantosPCTuner`, in the same form, so a line can be copied over after a look. Set `date` to today, run the self-test (checks 138 to 141 name every part it doesn't know) and push it to `main`.
