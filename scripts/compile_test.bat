@echo off
echo === Compiling SkyrimTTS_AutoWalk.psc ===
echo.
"C:\Program Files (x86)\Steam\steamapps\common\Skyrim Special Edition 1946180\Papyrus Compiler\PapyrusCompiler.exe" "c:\Users\marcd\source\repos\SkyrimCK-MCP\scripts\SkyrimTTS_AutoWalk.psc" -i="c:\Users\marcd\source\repos\SkyrimCK-MCP\scripts;C:\Program Files (x86)\Steam\steamapps\common\Skyrim Special Edition\Data\Scripts\Source;C:\Program Files (x86)\Steam\steamapps\common\Skyrim Special Edition 1946180\Data\Source\Scripts" -o="c:\Users\marcd\source\repos\SkyrimCK-MCP\scripts" -f="TESV_Papyrus_Flags.flg"
echo.
echo Exit code: %ERRORLEVEL%
echo.
dir "c:\Users\marcd\source\repos\SkyrimCK-MCP\scripts\SkyrimTTS_AutoWalk.pex" 2>nul
if errorlevel 1 echo No .pex file found
