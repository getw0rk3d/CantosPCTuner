CANTOS PC TUNER: OFFLINE FOLDER

Keep this folder next to CantosPCTuner.exe, for example on a flash drive. With it, Cantos PC Tuner
can install things on PCs that have no internet.

Runtimes\
    Filled by Drivers -> Missing components -> "Save installers for offline use" (on a PC with internet).
    Has the official Microsoft installers: Visual C++ 2005-2022, DirectX (June 2010), .NET Desktop
    Runtime 10 and WebView2. That's about 500 MB.
    On a PC without internet, "Install ticked" uses these files. Only files signed by Microsoft are run.

Drivers\
    Drivers -> Overview -> "Back up drivers..." saves a PC's drivers here.
    "Install drivers from a folder..." installs drivers from any folder of .inf files on another PC
    (or the same one after a reset). Sub-folders are searched too.
    Tip: for a PC with no network driver, download the network (LAN/Wi-Fi) driver from the
    motherboard or laptop maker's site on another PC, unzip it in here, then use
    "Install drivers from a folder...".

NetFx3\
    Optional, for .NET Framework 3.5 without internet: copy the "sources\sxs" folder from a Windows
    ISO of the same Windows version into here.
