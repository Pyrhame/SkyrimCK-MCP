@echo off
echo Starting compilation...
"C:\Program Files (x86)\Steam\steamapps\common\Skyrim Special Edition 1946180\Papyrus Compiler\PapyrusCompiler.exe" "c:\Users\marcd\source\repos\SkyrimCK-MCP\scripts\SkyrimTTS_AutoWalk.psc" -i="C:\Program Files (x86)\Steam\steamapps\common\Skyrim Special Edition\Data\Scripts\Source;C:\Program Files (x86)\Steam\steamapps\common\Skyrim Special Edition 1946180\Data\Source\Scripts" -o="c:\Users\marcd\source\repos\SkyrimCK-MCP\scripts" -f="TESV_Papyrus_Flags.flg"
echo Exit code: %ERRORLEVEL%
dir c:\Users\marcd\source\repos\SkyrimCK-MCP\scripts\*.pex 2>nul || echo No .pex found
