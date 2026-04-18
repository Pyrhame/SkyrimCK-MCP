using esper;
using esper.setup;
using esper.resolution;
using esper.elements;
using esper.data;
using esper.plugins;

// === DumpPack: Find and dump a Travel package from Skyrim.esm ===
Console.WriteLine("=== DumpPack: Analyse des PACK Travel dans Skyrim.esm ===\n");

var skyrimPath = @"C:\Program Files (x86)\Steam\steamapps\common\Skyrim Special Edition\Data\Skyrim.esm";
if (!File.Exists(skyrimPath)) {
    Console.WriteLine($"ERREUR: {skyrimPath} introuvable");
    return;
}

// --- APPROACH: Use raw binary scan of the file to find PACK records ---
// esper's internal fields (bodyOffset, source, header) aren't public,
// so we scan the binary directly for maximum control.

Console.WriteLine("Scan binaire de Skyrim.esm pour trouver les PACK records...\n");

var fileBytes = File.ReadAllBytes(skyrimPath);
Console.WriteLine($"Fichier lu: {fileBytes.Length:N0} octets ({fileBytes.Length / 1024 / 1024} Mo)\n");

// Parse the file looking for PACK records inside GRUP PACK
// First, find the PACK GRUP
int FindGrup(byte[] data, string label, int startFrom = 0) {
    byte[] grupSig = System.Text.Encoding.ASCII.GetBytes("GRUP");
    byte[] labelBytes = System.Text.Encoding.ASCII.GetBytes(label);

    for (int i = startFrom; i < data.Length - 24; i++) {
        if (data[i] == grupSig[0] && data[i + 1] == grupSig[1] &&
            data[i + 2] == grupSig[2] && data[i + 3] == grupSig[3] &&
            data[i + 8] == labelBytes[0] && data[i + 9] == labelBytes[1] &&
            data[i + 10] == labelBytes[2] && data[i + 11] == labelBytes[3]) {
            // Check group type = 0 (top group)
            int groupType = BitConverter.ToInt32(data, i + 12);
            if (groupType == 0) return i;
        }
    }
    return -1;
}

int packGrupPos = FindGrup(fileBytes, "PACK");
if (packGrupPos < 0) {
    Console.WriteLine("ERREUR: GRUP PACK introuvable");
    return;
}

uint packGrupSize = BitConverter.ToUInt32(fileBytes, packGrupPos + 4);
Console.WriteLine($"GRUP PACK trouve a offset {packGrupPos}, taille={packGrupSize}\n");

// Iterate through records inside the GRUP
int pos = packGrupPos + 24; // Skip GRUP header
int grupEnd = packGrupPos + (int)packGrupSize;
var travelRecords = new List<(int offset, uint dataSize, string edid)>();
int totalRecords = 0;

while (pos < grupEnd - 24) {
    string sig = System.Text.Encoding.ASCII.GetString(fileBytes, pos, 4);

    if (sig == "GRUP") {
        // Skip nested group
        uint nestedSize = BitConverter.ToUInt32(fileBytes, pos + 4);
        pos += (int)nestedSize;
        continue;
    }

    if (sig != "PACK") {
        // Unexpected, skip ahead
        Console.WriteLine($"  WARN: signature inattendue '{sig}' a offset {pos}");
        break;
    }

    uint dataSize = BitConverter.ToUInt32(fileBytes, pos + 4);
    uint flags = BitConverter.ToUInt32(fileBytes, pos + 8);
    uint formId = BitConverter.ToUInt32(fileBytes, pos + 12);
    bool compressed = (flags & 0x00040000) != 0;

    int recDataStart = pos + 24;
    totalRecords++;

    // Try to read EDID from the start of record data
    string? edid = null;
    if (!compressed && recDataStart + 6 < grupEnd) {
        string firstSubSig = System.Text.Encoding.ASCII.GetString(fileBytes, recDataStart, 4);
        if (firstSubSig == "EDID") {
            ushort edidSize = BitConverter.ToUInt16(fileBytes, recDataStart + 4);
            edid = System.Text.Encoding.UTF8.GetString(fileBytes, recDataStart + 6, edidSize).TrimEnd('\0');
        }
    }

    if (edid != null && edid.Contains("Travel", StringComparison.OrdinalIgnoreCase)) {
        travelRecords.Add((pos, dataSize, edid));
    }

    pos = recDataStart + (int)dataSize;
}

Console.WriteLine($"Total: {totalRecords} records PACK, {travelRecords.Count} avec 'Travel' dans EDID\n");

if (travelRecords.Count == 0) {
    Console.WriteLine("Aucun package Travel trouve!");
    return;
}

// List all found Travel packages
Console.WriteLine("Packages Travel trouves:");
foreach (var (offset, ds, edid) in travelRecords) {
    uint fid = BitConverter.ToUInt32(fileBytes, offset + 12);
    Console.WriteLine($"  {edid} (FormID 0x{fid:X8}, offset={offset}, dataSize={ds})");
}

// Dump the first one in detail
void DumpPackRecord(int recOffset, uint recDataSize, string recEdid) {
    uint recFormId = BitConverter.ToUInt32(fileBytes, recOffset + 12);
    uint recFlags = BitConverter.ToUInt32(fileBytes, recOffset + 8);

    Console.WriteLine($"\n{'='} {'='} {'='} {'='} {'='} {'='} {'='} {'='} {'='} {'='} {'='} {'='}");
    Console.WriteLine($"DUMP DETAILLE: {recEdid}");
    Console.WriteLine($"FormID: 0x{recFormId:X8}");
    Console.WriteLine($"Record Flags: 0x{recFlags:X8}");
    Console.WriteLine($"Data Size: {recDataSize}");
    Console.WriteLine($"{'='} {'='} {'='} {'='} {'='} {'='} {'='} {'='} {'='} {'='} {'='} {'='}");

    int dataStart = recOffset + 24;
    int dataEnd = dataStart + (int)recDataSize;
    int p = dataStart;
    int subIdx = 0;

    while (p < dataEnd - 5) {
        string subSig = System.Text.Encoding.ASCII.GetString(fileBytes, p, 4);
        ushort subSize = BitConverter.ToUInt16(fileBytes, p + 4);

        // Handle XXXX extended size
        if (subSig == "XXXX") {
            uint extSize = BitConverter.ToUInt32(fileBytes, p + 6);
            Console.WriteLine($"  #{subIdx}: XXXX (extended size = {extSize})");
            p += 10;
            subIdx++;
            continue;
        }

        Console.WriteLine($"\n  #{subIdx}: {subSig} (taille={subSize})");

        // Hex dump (max 128 bytes)
        int dumpLen = Math.Min((int)subSize, 128);
        if (dumpLen > 0) {
            byte[] subData = new byte[dumpLen];
            Array.Copy(fileBytes, p + 6, subData, 0, dumpLen);
            Console.WriteLine($"    Hex: {BitConverter.ToString(subData).Replace("-", " ")}");
        }

        // Interpret by signature
        switch (subSig) {
            case "EDID":
                string edid = System.Text.Encoding.UTF8.GetString(fileBytes, p + 6, subSize).TrimEnd('\0');
                Console.WriteLine($"    -> Editor ID: {edid}");
                break;

            case "PKDT":
                if (subSize >= 12) {
                    uint generalFlags = BitConverter.ToUInt32(fileBytes, p + 6);
                    byte packType = fileBytes[p + 10];
                    byte interruptOverride = fileBytes[p + 11];
                    byte preferredSpeed = fileBytes[p + 12];
                    byte pkdtUnk = fileBytes[p + 13];
                    ushort interruptFlags = BitConverter.ToUInt16(fileBytes, p + 14);
                    ushort pkdtUnk2 = BitConverter.ToUInt16(fileBytes, p + 16);
                    Console.WriteLine($"    -> General Flags: 0x{generalFlags:X8}");
                    string[] flagNames = { "Offers Services", "bit1", "Must Complete", "Maintain Speed at Goal",
                        "bit4", "bit5", "Unlock at Start", "Unlock at End",
                        "bit8", "Continue if PC Near", "Once per Day", "bit11",
                        "bit12", "Preferred Speed", "bit14", "bit15",
                        "bit16", "Always Sneak", "Allow Swimming", "bit19",
                        "Ignore Combat", "Weapons Unequipped", "bit22", "Weapon Drawn",
                        "bit24", "bit25", "bit26", "No Combat Alert",
                        "bit28", "bit29", "bit30", "bit31" };
                    for (int bit = 0; bit < 32; bit++) {
                        if ((generalFlags & (1u << bit)) != 0)
                            Console.WriteLine($"      Flag: {flagNames[bit]} (bit {bit})");
                    }
                    string[] typeNames = { "Find", "Follow", "Escort", "Eat", "Sleep", "Wander",
                        "Travel", "Accompany", "Use Item At", "Ambush", "Flee Not Combat",
                        "?11?", "Sandbox", "Patrol", "Guard", "Dialogue", "Use Weapon",
                        "Find (v2)", "Package (18)", "Package Template", "?20?", "Activate",
                        "Alarm", "Flee", "Trespass", "Spectator", "React to Dead Body",
                        "Get Up from Chair (27)", "?28?", "Do Nothing", "?30?", "?31?",
                        "In My Space (32)", "?33?", "?34?", "?35?", "?36?" };
                    string typeName = packType < typeNames.Length ? typeNames[packType] : $"Unknown({packType})";
                    Console.WriteLine($"    -> Type: {packType} ({typeName})");
                    string[] speedNames = { "Walk", "Jog", "Run", "Fast Walk" };
                    string speedName = preferredSpeed < speedNames.Length ? speedNames[preferredSpeed] : $"Unknown({preferredSpeed})";
                    Console.WriteLine($"    -> Preferred Speed: {preferredSpeed} ({speedName})");
                    Console.WriteLine($"    -> Interrupt Override: {interruptOverride}");
                    Console.WriteLine($"    -> Interrupt Flags: 0x{interruptFlags:X4}");
                }
                break;

            case "PSDT":
                if (subSize >= 12) {
                    sbyte month = (sbyte)fileBytes[p + 6];
                    sbyte dayOfWeek = (sbyte)fileBytes[p + 7];
                    byte date = fileBytes[p + 8];
                    sbyte hour = (sbyte)fileBytes[p + 9];
                    sbyte minute = (sbyte)fileBytes[p + 10];
                    int duration = BitConverter.ToInt32(fileBytes, p + 14);
                    Console.WriteLine($"    -> Month: {month}, DayOfWeek: {dayOfWeek}, Date: {date}");
                    Console.WriteLine($"    -> Hour: {hour}, Minute: {minute}");
                    Console.WriteLine($"    -> Duration: {duration}");
                }
                break;

            case "PKCU":
                if (subSize >= 12) {
                    uint dataInputCount = BitConverter.ToUInt32(fileBytes, p + 6);
                    uint templateFormId = BitConverter.ToUInt32(fileBytes, p + 10);
                    uint versionCounter = BitConverter.ToUInt32(fileBytes, p + 14);
                    Console.WriteLine($"    -> Data Input Count: {dataInputCount}");
                    Console.WriteLine($"    -> Package Template FormID: 0x{templateFormId:X8}");
                    Console.WriteLine($"    -> Version Counter: {versionCounter}");
                }
                break;

            case "ANAM":
                if (subSize > 0) {
                    string anam = System.Text.Encoding.UTF8.GetString(fileBytes, p + 6, subSize).TrimEnd('\0');
                    Console.WriteLine($"    -> ANAM string: \"{anam}\"");
                }
                break;

            case "CNAM":
                if (subSize > 0) {
                    string cnam = System.Text.Encoding.UTF8.GetString(fileBytes, p + 6, subSize).TrimEnd('\0');
                    Console.WriteLine($"    -> CNAM string: \"{cnam}\"");
                }
                break;

            case "BNAM":
                if (subSize > 0) {
                    string bnam = System.Text.Encoding.UTF8.GetString(fileBytes, p + 6, subSize).TrimEnd('\0');
                    Console.WriteLine($"    -> BNAM string: \"{bnam}\"");
                }
                break;

            case "PNAM":
                if (subSize > 0) {
                    string pnam = System.Text.Encoding.UTF8.GetString(fileBytes, p + 6, subSize).TrimEnd('\0');
                    Console.WriteLine($"    -> PNAM procedure: \"{pnam}\"");
                }
                break;

            case "FNAM":
                if (subSize == 4) {
                    uint fnamVal = BitConverter.ToUInt32(fileBytes, p + 6);
                    Console.WriteLine($"    -> Procedure Flags: 0x{fnamVal:X8}");
                    if ((fnamVal & 1) != 0) Console.WriteLine($"      Success Completes Package");
                }
                break;

            case "PRCB":
                if (subSize >= 8) {
                    uint branchCount = BitConverter.ToUInt32(fileBytes, p + 6);
                    uint prcbFlags = BitConverter.ToUInt32(fileBytes, p + 10);
                    Console.WriteLine($"    -> Branch Count: {branchCount}");
                    Console.WriteLine($"    -> Flags: 0x{prcbFlags:X8}");
                    if ((prcbFlags & 1) != 0) Console.WriteLine($"      Repeat when Complete");
                }
                break;

            case "PKC2":
                if (subSize >= 1)
                    Console.WriteLine($"    -> Data Input Index: {fileBytes[p + 6]}");
                break;

            case "PKID":
                if (subSize >= 4) {
                    uint pkidFid = BitConverter.ToUInt32(fileBytes, p + 6);
                    Console.WriteLine($"    -> Idle FormID: 0x{pkidFid:X8}");
                }
                break;

            case "POBA":
                Console.WriteLine($"    -> EVENT HANDLER: OnBegin (marker)");
                break;

            case "POEA":
                Console.WriteLine($"    -> EVENT HANDLER: OnEnd (marker)");
                break;

            case "POCA":
                Console.WriteLine($"    -> EVENT HANDLER: OnChange (marker)");
                break;

            case "INAM":
                if (subSize >= 4) {
                    uint inamFid = BitConverter.ToUInt32(fileBytes, p + 6);
                    Console.WriteLine($"    -> Idle FormID: 0x{inamFid:X8}");
                }
                break;

            case "QNAM":
                if (subSize >= 4) {
                    uint qnamFid = BitConverter.ToUInt32(fileBytes, p + 6);
                    Console.WriteLine($"    -> Owner Quest FormID: 0x{qnamFid:X8}");
                }
                break;

            case "PLDT":
                if (subSize >= 12) {
                    int locType = BitConverter.ToInt32(fileBytes, p + 6);
                    uint locValue = BitConverter.ToUInt32(fileBytes, p + 10);
                    int locRadius = BitConverter.ToInt32(fileBytes, p + 14);
                    string[] locTypeNames = { "Near Reference", "In Cell", "Near Package Start",
                        "Near Editor Location", "Object ID", "Object Type", "Near Linked Ref",
                        "At Package Location", "Alias (reference)", "Alias (location)",
                        "Target", "Target (self)", "?12?", "?13?", "?14?", "?15?" };
                    string locTypeName = locType >= 0 && locType < locTypeNames.Length ? locTypeNames[locType] : $"Unknown({locType})";
                    Console.WriteLine($"    -> Location Type: {locType} ({locTypeName})");
                    Console.WriteLine($"    -> Location Value: 0x{locValue:X8} ({locValue})");
                    Console.WriteLine($"    -> Location Radius: {locRadius}");
                }
                break;

            case "PTDA":
                if (subSize >= 12) {
                    int targetType = BitConverter.ToInt32(fileBytes, p + 6);
                    uint targetValue = BitConverter.ToUInt32(fileBytes, p + 10);
                    int targetCount = BitConverter.ToInt32(fileBytes, p + 14);
                    string[] targetTypeNames = { "Specific Reference", "Object ID", "Object Type",
                        "Linked Reference", "Ref Alias", "?5?", "Self" };
                    string targetTypeName = targetType >= 0 && targetType < targetTypeNames.Length ? targetTypeNames[targetType] : $"Unknown({targetType})";
                    Console.WriteLine($"    -> Target Type: {targetType} ({targetTypeName})");
                    Console.WriteLine($"    -> Target Value: 0x{targetValue:X8}");
                    Console.WriteLine($"    -> Target Count/Distance: {targetCount}");
                }
                break;

            case "UNAM":
                if (subSize >= 1)
                    Console.WriteLine($"    -> Data Input Index: {fileBytes[p + 6]}");
                break;

            case "CTDA":
                if (subSize >= 32) {
                    byte ctdaOp = fileBytes[p + 6];
                    float compValue = BitConverter.ToSingle(fileBytes, p + 10);
                    ushort funcIndex = BitConverter.ToUInt16(fileBytes, p + 14);
                    Console.WriteLine($"    -> Operator: 0x{ctdaOp:X2}, CompValue: {compValue}, FuncIndex: {funcIndex}");
                }
                break;

            case "CITC":
                if (subSize >= 4) {
                    uint condCount = BitConverter.ToUInt32(fileBytes, p + 6);
                    Console.WriteLine($"    -> Condition Count: {condCount}");
                }
                break;

            case "SCHR":
                Console.WriteLine($"    -> Script Header");
                break;

            case "TPIC":
                Console.WriteLine($"    -> Procedure Tree Interrupt (count)");
                break;

            case "IDLF":
                if (subSize >= 1)
                    Console.WriteLine($"    -> Idle Flags: 0x{fileBytes[p + 6]:X2}");
                break;

            case "IDLC":
                if (subSize >= 1)
                    Console.WriteLine($"    -> Idle Count: {fileBytes[p + 6]}");
                break;

            case "IDLT":
                if (subSize >= 4) {
                    float idleTimer = BitConverter.ToSingle(fileBytes, p + 6);
                    Console.WriteLine($"    -> Idle Timer: {idleTimer}");
                }
                break;

            case "IDLA":
                if (subSize >= 4) {
                    uint idlaFid = BitConverter.ToUInt32(fileBytes, p + 6);
                    Console.WriteLine($"    -> Idle Animation FormID: 0x{idlaFid:X8}");
                }
                break;

            default:
                // Try as ASCII
                if (subSize > 0 && subSize < 256) {
                    bool isAscii = true;
                    for (int i = 0; i < subSize && isAscii; i++) {
                        byte b = fileBytes[p + 6 + i];
                        if (b != 0 && (b < 32 || b > 126)) isAscii = false;
                    }
                    if (isAscii) {
                        string strVal = System.Text.Encoding.ASCII.GetString(fileBytes, p + 6, subSize).TrimEnd('\0');
                        if (strVal.Length > 0) Console.WriteLine($"    -> ASCII: \"{strVal}\"");
                    }
                }
                break;
        }

        p += 6 + subSize;
        subIdx++;
    }

    Console.WriteLine($"\n  Total subrecords: {subIdx}");
}

// === KEY DUMPS ===

// 1. Dump the base "Travel" template (FormID 0x00016FAA) - this is what most Travel packages reference
var travelTemplate = travelRecords.FirstOrDefault(t => t.edid == "Travel");
if (travelTemplate.edid != null) {
    Console.WriteLine("\n\n*** IMPORTANT: BASE TRAVEL TEMPLATE ***");
    DumpPackRecord(travelTemplate.offset, travelTemplate.dataSize, travelTemplate.edid);
}

// 2. Dump HoldPositionWithTravel1024 (standalone with procedure tree, template=0x00000000)
var standalone = travelRecords.FirstOrDefault(t => t.edid == "HoldPositionWithTravel1024");
if (standalone.edid != null) {
    Console.WriteLine("\n\n*** STANDALONE PACKAGE WITH PROCEDURE TREE ***");
    DumpPackRecord(standalone.offset, standalone.dataSize, standalone.edid);
}

// 3. Dump a simple template-based Travel (e.g. StablesHorseTravel)
var simple = travelRecords.FirstOrDefault(t => t.edid == "StablesHorseTravel");
if (simple.edid != null) {
    Console.WriteLine("\n\n*** SIMPLE TEMPLATE-BASED TRAVEL ***");
    DumpPackRecord(simple.offset, simple.dataSize, simple.edid);
}

// 4. Also dump WhiterunKidFightSceneBraithTravel (first found, template-based)
Console.WriteLine("\n\n*** FIRST FOUND (TEMPLATE-BASED) ***");
DumpPackRecord(travelRecords[0].offset, travelRecords[0].dataSize, travelRecords[0].edid);

Console.WriteLine("\n=== Fin du dump ===");
