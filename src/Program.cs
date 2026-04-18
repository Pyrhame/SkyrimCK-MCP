using esper;
using esper.setup;
using esper.resolution;
using esper.elements;
using esper.data;
using esper.data.headers;
using esper.plugins;

// === SkyrimCK-MCP - Construction de l'ESP AutoWalk ===
Console.WriteLine("=== SkyrimCK-MCP - AutoWalk ESP ===");

// 1. Session esper pour Skyrim SE
var session = new Session(Games.SSE, new SessionOptions());

// 2. Charger le plugin vide comme base
var fixturePath = Path.GetFullPath(
    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "esper", "fixtures", "EmptyPlugin.esp")
);
var plugin = session.pluginManager.LoadPlugin(fixturePath);

// ============================================================
// QUETE : SkyrimTTS_AutoWalkQuest (FormID 0x800)
// ============================================================
Console.WriteLine("Creation de la quete...");
var questGroup = plugin.AddElement("QUST");
if (questGroup is not GroupRecord qGroup) {
    Console.WriteLine("ERREUR : impossible de creer le groupe QUST");
    return;
}

var questSig = Signature.FromString("QUST");
var questHeader = new TES4RecordHeader(questSig, 0x800);
var questDef = qGroup.def.GetMainRecordDef(questHeader);
var quest = new MainRecord(qGroup, questDef, questHeader);
quest.Initialize();
plugin.IndexRecord(quest);

// EDID - Editor ID
quest.AddElement("EDID");
quest.editorId = "SkyrimTTS_AutoWalkQuest";

// FULL - Display Name
quest.AddElement("FULL");
quest.SetValue("FULL", "SkyrimTTS AutoWalk");

// DNAM - General : Start Game Enabled, Priority 50
quest.AddElement("DNAM");
quest.SetValue(@"DNAM\Flags", "Start Game Enabled");
quest.SetValue(@"DNAM\Priority", "50");
quest.SetValue(@"DNAM\Type", "None");

// ALIASES
var aliases = quest.AddElement("Aliases");
if (aliases is not MemberArrayElement aliasArray) {
    Console.WriteLine("ERREUR : Aliases n'est pas un MemberArrayElement");
    return;
}

// Alias 0 : DstMarker (vide, rempli a l'execution par Papyrus via ForceRefTo)
var alias0 = aliasArray.AddEntry();
alias0.AddElement("ALST");
alias0.SetValue("ALST", "0");
alias0.AddElement("ALID");
alias0.SetValue("ALID", "DstMarker");

// Alias 1 : Traveler (Specific Reference = PlayerRef 0x14)
var alias1 = aliasArray.AddEntry();
alias1.AddElement("ALST");
alias1.SetValue("ALST", "1");
alias1.AddElement("ALID");
alias1.SetValue("ALID", "Traveler");
alias1.AddElement("ALFR");
alias1.SetValue("ALFR", "{Skyrim.esm:000014}");

// Alias 2 : HorseRef (Optional, vide au start - rempli par Papyrus avec
//   le cheval avant l'auto-mount du joueur).
// L'astuce SkyTrek/Tullius : pour qu'un cheval execute un Travel package
// pendant qu'un cavalier est dessus, le package doit avoir DEMARRE avant
// que le cavalier monte. Donc on remplit cet alias quand le cheval est
// libre, on appelle EvaluatePackage, le cheval commence a marcher, puis
// le moteur fait monter automatiquement le joueur via le flag "Ride Horse
// if possible" sur le package du Traveler.
var alias2 = aliasArray.AddEntry();
alias2.AddElement("ALST");
alias2.SetValue("ALST", "2");
alias2.AddElement("ALID");
alias2.SetValue("ALID", "HorseRef");
// Pas de ALFR : alias Optional, rempli dynamiquement par Papyrus.
// Le flag Optional + ALPC (TravelPackageHorse) sont ajoutes en POST-PATCH 2b.

// NEXT - Marker (separateur entre sections)
quest.AddElement("NEXT");

// ANAM - Next Alias ID (3 = prochain ID disponible)
quest.AddElement("ANAM");
quest.SetValue("ANAM", "3");

Console.WriteLine($"  {quest.editorId} (0x{quest.fileFormId:X})");
Console.WriteLine($"    Alias 0: DstMarker (vide)");
Console.WriteLine($"    Alias 1: Traveler (PlayerRef)");
Console.WriteLine($"    Alias 2: HorseRef (Optional + ALPC TravelPackageHorse)");

// ============================================================
// PACKAGE : SkyrimTTS_TravelPackage (FormID 0x801)
// ============================================================
Console.WriteLine("Creation du package Travel...");
var packGroup = plugin.AddElement("PACK");
if (packGroup is not GroupRecord pGroup) {
    Console.WriteLine("ERREUR : impossible de creer le groupe PACK");
    return;
}

var packSig = Signature.FromString("PACK");
var packHeader = new TES4RecordHeader(packSig, 0x801);
var packDef = pGroup.def.GetMainRecordDef(packHeader);
var pack = new MainRecord(pGroup, packDef, packHeader);
pack.Initialize();
plugin.IndexRecord(pack);

// EDID
pack.AddElement("EDID");
pack.editorId = "SkyrimTTS_TravelPackage";

// PKDT - Type 6 = Travel, Speed = Run
pack.AddElement("PKDT");
// SetValue("<6>") echoue car FormatUnion/TypeDecider n'a que 2 formats.
// On ecrit la valeur brute directement sur l'element.
var pkdtType = pack.GetElement(@"PKDT\Type") as ValueElement;
if (pkdtType != null) pkdtType.SetRawData(6);  // 6 = Travel
pack.SetValue(@"PKDT\Preferred Speed", "Run");
try { pack.SetValue(@"PKDT\General Flags", "Allow Swimming"); }
catch (Exception ex) { Console.WriteLine($"  WARN Allow Swimming: {ex.Message}"); }

// PSDT - Schedule : toujours actif (-1 = any)
pack.AddElement("PSDT");
pack.SetValue(@"PSDT\Month", "-1");
pack.SetValue(@"PSDT\Day of week", "Any");
pack.SetValue(@"PSDT\Hour", "-1");
pack.SetValue(@"PSDT\Minute", "-1");

// PKCU - Counter (requis pour tout PACK en SSE)
try {
    pack.AddElement("PKCU");
    pack.SetValue(@"PKCU\Data Input Count", "0");
    pack.SetValue(@"PKCU\Package Template", "{Null:000000}");
    pack.SetValue(@"PKCU\Version Counter (autoincremented)", "1");
    Console.WriteLine("  PKCU ajoute (standalone, pas de template)");
} catch (Exception ex) { Console.WriteLine($"  WARN PKCU: {ex.Message}"); }

Console.WriteLine($"  {pack.editorId} (0x{pack.fileFormId:X})");

// ============================================================
// PACKAGE 2 : SkyrimTTS_HorseTravelPackage (FormID 0x812)
// Travel package destine au cheval (HorseRef alias).
// Pattern SkyTrek : le cheval doit avoir son propre Travel package qui
// tourne AVANT que le joueur monte dessus, pour que le pathfinding
// continue pendant que le cavalier est en place.
// Reconstruit completement en POST-PATCH 2c2 (comme le 1er PACK).
// Cet element esper sert juste a creer le squelette du record.
// ============================================================
Console.WriteLine("Creation du package Travel HORSE...");
var packHorseSig = Signature.FromString("PACK");
var packHorseHeader = new TES4RecordHeader(packHorseSig, 0x812);
var packHorseDef = pGroup.def.GetMainRecordDef(packHorseHeader);
var packHorse = new MainRecord(pGroup, packHorseDef, packHorseHeader);
packHorse.Initialize();
plugin.IndexRecord(packHorse);

packHorse.AddElement("EDID");
packHorse.editorId = "SkyrimTTS_HorseTravelPackage";

packHorse.AddElement("PKDT");
var pkdtTypeH = packHorse.GetElement(@"PKDT\Type") as ValueElement;
if (pkdtTypeH != null) pkdtTypeH.SetRawData(6);  // 6 = Travel
packHorse.SetValue(@"PKDT\Preferred Speed", "Run");
try { packHorse.SetValue(@"PKDT\General Flags", "Allow Swimming"); }
catch (Exception ex) { Console.WriteLine($"  WARN Allow Swimming horse: {ex.Message}"); }

packHorse.AddElement("PSDT");
packHorse.SetValue(@"PSDT\Month", "-1");
packHorse.SetValue(@"PSDT\Day of week", "Any");
packHorse.SetValue(@"PSDT\Hour", "-1");
packHorse.SetValue(@"PSDT\Minute", "-1");

try {
    packHorse.AddElement("PKCU");
    packHorse.SetValue(@"PKCU\Data Input Count", "0");
    packHorse.SetValue(@"PKCU\Package Template", "{Null:000000}");
    packHorse.SetValue(@"PKCU\Version Counter (autoincremented)", "1");
} catch (Exception ex) { Console.WriteLine($"  WARN PKCU horse: {ex.Message}"); }

Console.WriteLine($"  {packHorse.editorId} (0x{packHorse.fileFormId:X})");

// ============================================================
// SCENE : SkyrimTTS_WalkScene (FormID 0x802)
// ============================================================
Console.WriteLine("Creation de la scene...");
var scenGroup = plugin.AddElement("SCEN");
if (scenGroup is not GroupRecord sGroup) {
    Console.WriteLine("ERREUR : impossible de creer le groupe SCEN");
    return;
}

var scenSig = Signature.FromString("SCEN");
var scenHeader = new TES4RecordHeader(scenSig, 0x802);
var scenDef = sGroup.def.GetMainRecordDef(scenHeader);
var scen = new MainRecord(sGroup, scenDef, scenHeader);
scen.Initialize();
plugin.IndexRecord(scen);

// EDID
scen.AddElement("EDID");
scen.editorId = "SkyrimTTS_WalkScene";

// FNAM - Scene Flags (Interruptible)
scen.AddElement("FNAM");
try { scen.SetValue("FNAM", "Interruptible"); }
catch { Console.WriteLine("  WARN: FNAM flags non reconnus, laisse vide"); }

// --- PHASES : 1 phase minimale ---
try {
    var phases = scen.AddElement("Phases");
    if (phases is MemberArrayElement phaseArray) {
        var phase0 = phaseArray.AddEntry();
        phase0.AddElement("HNAM");  // Phase Start marker
        phase0.AddElement("NAM0"); // Name (vide)
        phase0.AddElement("NEXT"); // Marker
        phase0.AddElement("NEXT"); // Marker
        phase0.AddElement("WNAM");
        phase0.SetValue("WNAM", "200");
        phase0.AddElement("HNAM");  // Phase End marker
        Console.WriteLine("  Phase 0 ajoutee");
    }
} catch (Exception ex) { Console.WriteLine($"  WARN Phases: {ex.Message}"); }

// --- ACTORS : 1 acteur = Traveler (alias 1) ---
try {
    var actors = scen.AddElement("Actors");
    if (actors is MemberArrayElement actorArray) {
        var actor0 = actorArray.AddEntry();
        actor0.AddElement("ALID");
        actor0.SetValue("ALID", "1");  // alias index 1 = Traveler
        actor0.AddElement("LNAM");     // Flags (vide)
        actor0.AddElement("DNAM");     // Behaviour Flags (vide)
        Console.WriteLine("  Actor 0 = Traveler (alias 1)");
    }
} catch (Exception ex) { Console.WriteLine($"  WARN Actors: {ex.Message}"); }

// --- ACTIONS : 1 action Package qui execute TravelPackage ---
try {
    var actions = scen.AddElement("Actions");
    if (actions is MemberArrayElement actionArray) {
        var action0 = actionArray.AddEntry();
        action0.AddElement("ANAM");
        action0.SetValue("ANAM", "Package");  // Type 1 = Package
        action0.AddElement("NAM0");            // Name (vide)
        action0.AddElement("ALID");
        action0.SetValue("ALID", "1");         // Actor ID = 1 (Traveler)
        action0.AddElement("INAM");
        action0.SetValue("INAM", "0");         // Index 0
        action0.AddElement("SNAM");
        action0.SetValue("SNAM", "0");         // Start Phase 0
        action0.AddElement("ENAM");
        action0.SetValue("ENAM", "0");         // End Phase 0
        // Packages : reference a notre TravelPackage 0x801
        try {
            var packages = action0.AddElement("Packages");
            if (packages is MemberArrayElement pkgArray) {
                var pkgRef = pkgArray.AddEntry();
                pkgRef.AddElement("PNAM");
                pkgRef.SetValue("PNAM", "{EmptyPlugin.esp:000801}");
                Console.WriteLine("  Action 0 = Package -> TravelPackage (0x801)");
            }
        } catch (Exception ex) { Console.WriteLine($"  WARN Packages: {ex.Message}"); }
        // Note: pas de ANAM End Marker (un seul ANAM par action)
        Console.WriteLine("  Action 0 ajoutee");
    }
} catch (Exception ex) { Console.WriteLine($"  WARN Actions: {ex.Message}"); }

// PNAM - Quest parent (notre quete 0x800)
scen.AddElement("PNAM");
scen.SetValue("PNAM", "{EmptyPlugin.esp:000800}");

// INAM - Last Action Index
scen.AddElement("INAM");
scen.SetValue("INAM", "1");  // 1 action (index 0), next = 1

Console.WriteLine($"  {scen.editorId} (0x{scen.fileFormId:X})");

// ============================================================
// QUETE MCM : SkyrimTTS_MCMQuest (FormID 0x809)
// Menu de configuration accessible via SkyUI MCM
// ============================================================
Console.WriteLine("Creation de la quete MCM...");

// Réutiliser le groupe QUST existant (qGroup)
var mcmQuestHeader = new TES4RecordHeader(questSig, 0x809);
var mcmQuestDef = qGroup.def.GetMainRecordDef(mcmQuestHeader);
var mcmQuest = new MainRecord(qGroup, mcmQuestDef, mcmQuestHeader);
mcmQuest.Initialize();
plugin.IndexRecord(mcmQuest);

// EDID
mcmQuest.AddElement("EDID");
mcmQuest.editorId = "SkyrimTTS_MCMQuest";

// DNAM - Start Game Enabled, Priority 0
mcmQuest.AddElement("DNAM");
mcmQuest.SetValue(@"DNAM\Flags", "Start Game Enabled");
mcmQuest.SetValue(@"DNAM\Priority", "0");
mcmQuest.SetValue(@"DNAM\Type", "None");

// ALIASES
var mcmAliases = mcmQuest.AddElement("Aliases");
if (mcmAliases is MemberArrayElement mcmAliasArray) {
    // Alias 0 : PlayerAlias (Specific Reference = PlayerRef 0x14)
    var playerAlias = mcmAliasArray.AddEntry();
    playerAlias.AddElement("ALST");
    playerAlias.SetValue("ALST", "0");
    playerAlias.AddElement("ALID");
    playerAlias.SetValue("ALID", "PlayerAlias");
    playerAlias.AddElement("ALFR");
    playerAlias.SetValue("ALFR", "{Skyrim.esm:000014}");
    Console.WriteLine("    Alias 0: PlayerAlias (PlayerRef)");
} else {
    Console.WriteLine("  ERREUR: MCM Aliases n'est pas un MemberArrayElement");
}

// NEXT - Marker
mcmQuest.AddElement("NEXT");

// ANAM - Next Alias ID (1 = prochain disponible)
mcmQuest.AddElement("ANAM");
mcmQuest.SetValue("ANAM", "1");

Console.WriteLine($"  {mcmQuest.editorId} (0x{mcmQuest.fileFormId:X})");

// ============================================================
// QUETE MOUNTED : SkyrimTTS_MountedAutoWalkQuest (FormID 0x813)
// Quete dediee a l'autowalk monte. Pattern SkyTrek :
// on Stop()/Start() cette quete a chaque autowalk monte pour
// rafraichir l'attachement ALPC du Travel package au cheval.
// Start Game Disabled : pas demarree au load.
// ============================================================
Console.WriteLine("Creation de la quete Mounted...");
var mountedQuestHeader = new TES4RecordHeader(questSig, 0x813);
var mountedQuestDef = qGroup.def.GetMainRecordDef(mountedQuestHeader);
var mountedQuest = new MainRecord(qGroup, mountedQuestDef, mountedQuestHeader);
mountedQuest.Initialize();
plugin.IndexRecord(mountedQuest);

mountedQuest.AddElement("EDID");
mountedQuest.editorId = "SkyrimTTS_MountedAutoWalkQuest";

// DNAM patche en POST-PATCH (start disabled, on lance via script)
mountedQuest.AddElement("DNAM");

// ALIASES de la quete mounted :
// Alias 0 : MountedDstMarker (Optional, rempli par script avant Start)
// Alias 1 : MountedTraveler (Specific Reference = PlayerRef)
// Alias 2 : MountedHorse (Optional, rempli par script avec le cheval avant Start)
var mountedAliases = mountedQuest.AddElement("Aliases");
if (mountedAliases is MemberArrayElement mountedAliasArray) {
    var mAlias0 = mountedAliasArray.AddEntry();
    mAlias0.AddElement("ALST");
    mAlias0.SetValue("ALST", "0");
    mAlias0.AddElement("ALID");
    mAlias0.SetValue("ALID", "MountedDstMarker");

    var mAlias1 = mountedAliasArray.AddEntry();
    mAlias1.AddElement("ALST");
    mAlias1.SetValue("ALST", "1");
    mAlias1.AddElement("ALID");
    mAlias1.SetValue("ALID", "MountedTraveler");
    mAlias1.AddElement("ALFR");
    mAlias1.SetValue("ALFR", "{Skyrim.esm:000014}");

    var mAlias2 = mountedAliasArray.AddEntry();
    mAlias2.AddElement("ALST");
    mAlias2.SetValue("ALST", "2");
    mAlias2.AddElement("ALID");
    mAlias2.SetValue("ALID", "MountedHorse");
    Console.WriteLine("    Alias 0: MountedDstMarker (Optional)");
    Console.WriteLine("    Alias 1: MountedTraveler (PlayerRef)");
    Console.WriteLine("    Alias 2: MountedHorse (Optional + ALPC)");
} else {
    Console.WriteLine("  ERREUR: Mounted Aliases n'est pas un MemberArrayElement");
}

mountedQuest.AddElement("NEXT");
mountedQuest.AddElement("ANAM");
mountedQuest.SetValue("ANAM", "3");

Console.WriteLine($"  {mountedQuest.editorId} (0x{mountedQuest.fileFormId:X})");

// ============================================================
// PACKAGE 3 : SkyrimTTS_MountedTravelPackagePlayer (FormID 0x814)
// Travel package pour le joueur dans le mode mounted.
// Differences vs le PACK 0x801 :
//  - Attache a MountedTraveler alias de la quete 0x813
//  - "Ride Horse if possible" = FALSE (le joueur est deja sur le cheval,
//    pas besoin d'auto-mount)
// Reconstruit completement en POST-PATCH 2c3 (apres MCM patches).
// ============================================================
Console.WriteLine("Creation du package Travel MOUNTED PLAYER...");
var packMPSig = Signature.FromString("PACK");
var packMPHeader = new TES4RecordHeader(packMPSig, 0x814);
var packMPDef = pGroup.def.GetMainRecordDef(packMPHeader);
var packMP = new MainRecord(pGroup, packMPDef, packMPHeader);
packMP.Initialize();
plugin.IndexRecord(packMP);

packMP.AddElement("EDID");
packMP.editorId = "SkyrimTTS_MountedTravelPackagePlayer";

packMP.AddElement("PKDT");
var pkdtTypeMP = packMP.GetElement(@"PKDT\Type") as ValueElement;
if (pkdtTypeMP != null) pkdtTypeMP.SetRawData(6);
packMP.SetValue(@"PKDT\Preferred Speed", "Run");
try { packMP.SetValue(@"PKDT\General Flags", "Allow Swimming"); }
catch (Exception ex) { Console.WriteLine($"  WARN Allow Swimming MP: {ex.Message}"); }

packMP.AddElement("PSDT");
packMP.SetValue(@"PSDT\Month", "-1");
packMP.SetValue(@"PSDT\Day of week", "Any");
packMP.SetValue(@"PSDT\Hour", "-1");
packMP.SetValue(@"PSDT\Minute", "-1");

try {
    packMP.AddElement("PKCU");
    packMP.SetValue(@"PKCU\Data Input Count", "0");
    packMP.SetValue(@"PKCU\Package Template", "{Null:000000}");
    packMP.SetValue(@"PKCU\Version Counter (autoincremented)", "1");
} catch (Exception ex) { Console.WriteLine($"  WARN PKCU MP: {ex.Message}"); }

Console.WriteLine($"  {packMP.editorId} (0x{packMP.fileFormId:X})");

// ============================================================
// PACKAGE 4 : SkyrimTTS_MountedTravelPackageHorse (FormID 0x815)
// Travel package pour le cheval dans le mode mounted.
// Identique au PACK 0x812 mais attache a MountedHorse alias de
// la quete mounted (0x813).
// ============================================================
Console.WriteLine("Creation du package Travel MOUNTED HORSE...");
var packMHSig = Signature.FromString("PACK");
var packMHHeader = new TES4RecordHeader(packMHSig, 0x815);
var packMHDef = pGroup.def.GetMainRecordDef(packMHHeader);
var packMH = new MainRecord(pGroup, packMHDef, packMHHeader);
packMH.Initialize();
plugin.IndexRecord(packMH);

packMH.AddElement("EDID");
packMH.editorId = "SkyrimTTS_MountedTravelPackageHorse";

packMH.AddElement("PKDT");
var pkdtTypeMH = packMH.GetElement(@"PKDT\Type") as ValueElement;
if (pkdtTypeMH != null) pkdtTypeMH.SetRawData(6);
packMH.SetValue(@"PKDT\Preferred Speed", "Run");
try { packMH.SetValue(@"PKDT\General Flags", "Allow Swimming"); }
catch (Exception ex) { Console.WriteLine($"  WARN Allow Swimming MH: {ex.Message}"); }

packMH.AddElement("PSDT");
packMH.SetValue(@"PSDT\Month", "-1");
packMH.SetValue(@"PSDT\Day of week", "Any");
packMH.SetValue(@"PSDT\Hour", "-1");
packMH.SetValue(@"PSDT\Minute", "-1");

try {
    packMH.AddElement("PKCU");
    packMH.SetValue(@"PKCU\Data Input Count", "0");
    packMH.SetValue(@"PKCU\Package Template", "{Null:000000}");
    packMH.SetValue(@"PKCU\Version Counter (autoincremented)", "1");
} catch (Exception ex) { Console.WriteLine($"  WARN PKCU MH: {ex.Message}"); }

Console.WriteLine($"  {packMH.editorId} (0x{packMH.fileFormId:X})");

// ============================================================
// SAUVEGARDE
// ============================================================
var outputDir = Path.GetFullPath(
    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "output")
);
Directory.CreateDirectory(outputDir);
var outputPath = Path.Combine(outputDir, "SkyrimTTS_AutoWalk.esp");
if (File.Exists(outputPath)) File.Delete(outputPath);
plugin.Save(outputPath);

var fileSize = new FileInfo(outputPath).Length;
Console.WriteLine($"\nESP sauvegarde : {outputPath} ({fileSize} octets)");

// ============================================================
// POST-PATCH 1: Fix TES4 header (remove DELE, fix numRecords)
// ============================================================
Console.WriteLine("\nCorrection du header TES4...");
{
    var espBytes = File.ReadAllBytes(outputPath);

    // Build a clean TES4 record
    using var headerMs = new MemoryStream();
    var hw = new BinaryWriter(headerMs);

    // HEDR subrecord: version 1.70, numRecords=3, nextObjectId=0x803
    hw.Write(System.Text.Encoding.ASCII.GetBytes("HEDR"));
    hw.Write((UInt16)12);  // data size
    hw.Write(1.71f);       // version (SSE = 1.71)
    hw.Write((Int32)26);   // numRecords (3 QUST + 4 PACK + SCEN + 7 SNDR + 7 SOUN + CELL + 3 REFR gates)
    hw.Write((Int32)0x816);// nextObjectId (after 0x815 horse mounted PACK)

    // CNAM subrecord: author
    var author = System.Text.Encoding.UTF8.GetBytes("SkyrimCK-MCP\0");
    hw.Write(System.Text.Encoding.ASCII.GetBytes("CNAM"));
    hw.Write((UInt16)author.Length);
    hw.Write(author);

    // SNAM subrecord: description
    var desc = System.Text.Encoding.UTF8.GetBytes("AutoWalk and accessibility sounds for SkyrimNVDA.\0");
    hw.Write(System.Text.Encoding.ASCII.GetBytes("SNAM"));
    hw.Write((UInt16)desc.Length);
    hw.Write(desc);

    // MAST subrecord: Skyrim.esm
    var master = System.Text.Encoding.UTF8.GetBytes("Skyrim.esm\0");
    hw.Write(System.Text.Encoding.ASCII.GetBytes("MAST"));
    hw.Write((UInt16)master.Length);
    hw.Write(master);

    // DATA subrecord (required after each MAST, 8 bytes of zeros)
    hw.Write(System.Text.Encoding.ASCII.GetBytes("DATA"));
    hw.Write((UInt16)8);
    hw.Write((Int64)0);

    // INTV subrecord (internal version counter)
    hw.Write(System.Text.Encoding.ASCII.GetBytes("INTV"));
    hw.Write((UInt16)4);
    hw.Write((UInt32)1);

    var headerSubrecords = headerMs.ToArray();

    // Build new TES4 record header (24 bytes)
    using var tes4Ms = new MemoryStream();
    var tw = new BinaryWriter(tes4Ms);
    tw.Write(System.Text.Encoding.ASCII.GetBytes("TES4"));
    tw.Write((UInt32)headerSubrecords.Length);  // dataSize
    tw.Write((UInt32)0);     // flags
    tw.Write((UInt32)0);     // formId
    tw.Write((UInt32)0);     // timestamp
    tw.Write((UInt32)44);    // version (SSE = 44)
    tw.Write(headerSubrecords);

    var newTes4 = tes4Ms.ToArray();

    // Find where old TES4 record ends (24 bytes header + old dataSize)
    uint oldDataSize = BitConverter.ToUInt32(espBytes, 4);
    int oldTes4End = 24 + (int)oldDataSize;

    // Build new ESP: new TES4 + everything after old TES4
    var newEsp = new byte[newTes4.Length + (espBytes.Length - oldTes4End)];
    Array.Copy(newTes4, 0, newEsp, 0, newTes4.Length);
    Array.Copy(espBytes, oldTes4End, newEsp, newTes4.Length, espBytes.Length - oldTes4End);

    File.WriteAllBytes(outputPath, newEsp);
    Console.WriteLine($"  Header TES4 corrige ({newTes4.Length} octets, ancien: {oldTes4End})");
    Console.WriteLine($"  ESP apres fix header: {newEsp.Length} octets");
}

// ============================================================
// POST-PATCH 2: Inject VMAD subrecord into QUST record
// ============================================================
Console.WriteLine("\nInjection du VMAD (script Papyrus)...");

// Build VMAD binary data
// Format: version(2) + objFormat(2) + scriptCount(2) + scripts + fragmentCount(2) + aliasCount(2)
using (var ms = new MemoryStream()) {
    var bw = new BinaryWriter(ms);

    // VMAD header
    bw.Write((Int16)5);    // Version
    bw.Write((Int16)2);    // Object Format v2

    // Script count = 1
    bw.Write((UInt16)1);

    // Script: SkyrimTTS_AutoWalk
    var scriptName = System.Text.Encoding.UTF8.GetBytes("SkyrimTTS_AutoWalk");
    bw.Write((UInt16)scriptName.Length);
    bw.Write(scriptName);
    bw.Write((byte)0);    // Flags: 0 = Local

    // Properties count = 9 (5 base + 4 mounted)
    bw.Write((UInt16)9);

    // Helper: write an Object property
    void WriteObjectProperty(string name, Int16 alias, UInt32 formId) {
        var nameBytes = System.Text.Encoding.UTF8.GetBytes(name);
        bw.Write((UInt16)nameBytes.Length);
        bw.Write(nameBytes);
        bw.Write((byte)1);    // Type: Object
        bw.Write((byte)1);    // Flags: Edited
        // Object v2: unused(2) + alias(2) + formId(4)
        bw.Write((UInt16)0);       // Unused
        bw.Write((Int16)alias);    // Alias (-1 = none)
        bw.Write((UInt32)formId);  // FormID
    }

    // Property 1: DstMarker -> alias 0 of quest 0x800 (our plugin = index 01)
    WriteObjectProperty("DstMarker", 0, 0x01000800);

    // Property 2: PlayerRef -> actor 0x14 (Skyrim.esm = index 00)
    WriteObjectProperty("PlayerRef", -1, 0x00000014);

    // Property 3: Traveler -> alias 1 of quest 0x800 (our plugin = index 01)
    WriteObjectProperty("Traveler", 1, 0x01000800);

    // Property 4: WalkScene -> scene 0x802 (our plugin = index 01)
    WriteObjectProperty("WalkScene", -1, 0x01000802);

    // Property 5: HorseRef -> alias 2 of quest 0x800 (legacy, kept for compat)
    WriteObjectProperty("HorseRef", 2, 0x01000800);

    // Property 6: MountedQuest -> dedicated mounted quest 0x813
    WriteObjectProperty("MountedQuest", -1, 0x01000813);

    // Property 7: MountedDstMarker -> alias 0 of mounted quest 0x813
    WriteObjectProperty("MountedDstMarker", 0, 0x01000813);

    // Property 8: MountedTraveler -> alias 1 of mounted quest 0x813
    WriteObjectProperty("MountedTraveler", 1, 0x01000813);

    // Property 9: MountedHorse -> alias 2 of mounted quest 0x813
    WriteObjectProperty("MountedHorse", 2, 0x01000813);

    // Quest fragments: unknown=2, fragmentCount=0, fileName empty
    bw.Write((byte)2);    // Unknown (always 2 in SSE)
    bw.Write((UInt16)0);  // Fragment count = 0
    bw.Write((UInt16)0);  // fileName length = 0 (no fragments)

    // Alias scripts: count = 1 (MQ105Fix on Traveler alias)
    bw.Write((UInt16)1);

    // Alias entry: Traveler (alias 1)
    // ScriptPropertyObject (Object v2): unused(2) + alias(2) + formId(4)
    bw.Write((UInt16)0);           // Unused
    bw.Write((Int16)1);            // Alias ID = 1 (Traveler)
    bw.Write((UInt32)0x01000800);  // FormID = our quest

    // Alias VMAD header (nested)
    bw.Write((Int16)5);    // Version
    bw.Write((Int16)2);    // Object Format v2

    // Alias script count = 1
    bw.Write((UInt16)1);

    // Script: SkyrimTTS_MQ105Fix
    var aliasScriptName = System.Text.Encoding.UTF8.GetBytes("SkyrimTTS_MQ105Fix");
    bw.Write((UInt16)aliasScriptName.Length);
    bw.Write(aliasScriptName);
    bw.Write((byte)0);    // Flags: 0 = Local
    bw.Write((UInt16)0);  // Property count = 0 (no properties needed)

    var vmadData = ms.ToArray();
    Console.WriteLine($"  VMAD data: {vmadData.Length} octets");

    // Build VMAD subrecord: signature(4) + dataSize(2) + data
    using (var subMs = new MemoryStream()) {
        var subBw = new BinaryWriter(subMs);
        subBw.Write(System.Text.Encoding.ASCII.GetBytes("VMAD"));  // Signature
        subBw.Write((UInt16)vmadData.Length);                       // Data size
        subBw.Write(vmadData);                                     // Data
        var vmadSubrecord = subMs.ToArray();

        // Read the ESP, find QUST record, inject VMAD after EDID
        var espBytes = File.ReadAllBytes(outputPath);
        Console.WriteLine($"  ESP original: {espBytes.Length} octets");

        // Find "QUST" record signature in the file
        // TES4 group header is 24 bytes: signature(4) + groupSize(4) + label(4) + groupType(4) + stamp(4) + unknown(4)
        // Record header is 24 bytes: signature(4) + dataSize(4) + flags(4) + formId(4) + timestamp(4) + version(4)
        // After record header: subrecords start

        // Find QUST record: skip GRUP headers (GRUP label contains "QUST" too)
        // GRUP format: GRUP(4) + size(4) + label(4) + type(4) + stamp(4) + unknown(4) = 24 bytes
        // The label "QUST" is at GRUP_start + 8, so GRUP is at label_pos - 8
        int questRecordPos = -1;
        for (int i = 0; i < espBytes.Length - 4; i++) {
            if (espBytes[i] == (byte)'Q' && espBytes[i+1] == (byte)'U' &&
                espBytes[i+2] == (byte)'S' && espBytes[i+3] == (byte)'T') {
                // Check if GRUP label (GRUP is at i-8)
                if (i >= 8 && espBytes[i-8] == (byte)'G' && espBytes[i-7] == (byte)'R' &&
                    espBytes[i-6] == (byte)'U' && espBytes[i-5] == (byte)'P') {
                    continue; // GRUP label, skip
                }
                // Also skip if this IS "GRUP" header itself (impossible since sig is QUST)
                // Check formId to confirm it's our quest (0x800 = 0x00000800)
                uint fid = BitConverter.ToUInt32(espBytes, i + 12);
                if (fid == 0x01000800) {  // FormID with load order
                    questRecordPos = i;
                    Console.WriteLine($"  QUST record found at offset {questRecordPos} (FormID 0x{fid:X})");
                    break;
                }
            }
        }

        if (questRecordPos < 0) {
            Console.WriteLine("  ERREUR: QUST record not found in ESP!");
        } else {
            // Read record data size (4 bytes after signature)
            uint questDataSize = BitConverter.ToUInt32(espBytes, questRecordPos + 4);

            // Subrecords start at questRecordPos + 24 (after record header)
            int subrecordStart = questRecordPos + 24;

            // Find EDID subrecord end (insert VMAD right after EDID)
            // EDID subrecord: sig(4) + dataSize(2) + data
            if (espBytes[subrecordStart] == (byte)'E' && espBytes[subrecordStart+1] == (byte)'D' &&
                espBytes[subrecordStart+2] == (byte)'I' && espBytes[subrecordStart+3] == (byte)'D') {
                ushort edidDataSize = BitConverter.ToUInt16(espBytes, subrecordStart + 4);
                int insertPos = subrecordStart + 6 + edidDataSize;
                Console.WriteLine($"  Insert VMAD at offset {insertPos} (after EDID)");

                // Build new ESP: before insert + VMAD + after insert
                var newEsp = new byte[espBytes.Length + vmadSubrecord.Length];
                Array.Copy(espBytes, 0, newEsp, 0, insertPos);
                Array.Copy(vmadSubrecord, 0, newEsp, insertPos, vmadSubrecord.Length);
                Array.Copy(espBytes, insertPos, newEsp, insertPos + vmadSubrecord.Length, espBytes.Length - insertPos);

                // Update QUST record data size
                uint newDataSize = questDataSize + (uint)vmadSubrecord.Length;
                var dataSizeBytes = BitConverter.GetBytes(newDataSize);
                Array.Copy(dataSizeBytes, 0, newEsp, questRecordPos + 4, 4);

                // Update GRUP size (QUST group header is before the record)
                // Find GRUP header: search backwards from questRecordPos
                int grupPos = -1;
                for (int i = questRecordPos - 24; i >= 0; i--) {
                    if (newEsp[i] == (byte)'G' && newEsp[i+1] == (byte)'R' &&
                        newEsp[i+2] == (byte)'U' && newEsp[i+3] == (byte)'P') {
                        grupPos = i;
                        break;
                    }
                }
                if (grupPos >= 0) {
                    uint grupSize = BitConverter.ToUInt32(newEsp, grupPos + 4);
                    uint newGrupSize = grupSize + (uint)vmadSubrecord.Length;
                    var grupSizeBytes = BitConverter.GetBytes(newGrupSize);
                    Array.Copy(grupSizeBytes, 0, newEsp, grupPos + 4, 4);
                    Console.WriteLine($"  GRUP size: {grupSize} -> {newGrupSize}");
                }

                File.WriteAllBytes(outputPath, newEsp);
                Console.WriteLine($"  ESP apres VMAD: {newEsp.Length} octets");
            } else {
                Console.WriteLine($"  ERREUR: First subrecord is not EDID!");
            }
        }
    }
}

// ============================================================
// POST-PATCH 2b: Fix DNAM (empty -> 12 bytes) and add FNAM to aliases
// ============================================================
Console.WriteLine("\nCorrection DNAM et FNAM aliases...");
{
    var espBytes = File.ReadAllBytes(outputPath);

    // Helper: find byte pattern in array starting from offset
    int FindPattern(byte[] data, byte[] pattern, int startFrom) {
        for (int i = startFrom; i <= data.Length - pattern.Length; i++) {
            bool match = true;
            for (int j = 0; j < pattern.Length; j++) {
                if (data[i + j] != pattern[j]) { match = false; break; }
            }
            if (match) return i;
        }
        return -1;
    }

    // Find QUST record
    int questPos = -1;
    for (int i = 0; i < espBytes.Length - 16; i++) {
        if (espBytes[i] == (byte)'Q' && espBytes[i+1] == (byte)'U' &&
            espBytes[i+2] == (byte)'S' && espBytes[i+3] == (byte)'T') {
            if (i >= 8 && espBytes[i-8] == (byte)'G' && espBytes[i-7] == (byte)'R' &&
                espBytes[i-6] == (byte)'U' && espBytes[i-5] == (byte)'P') continue;
            uint fid = BitConverter.ToUInt32(espBytes, i + 12);
            if (fid == 0x01000800) { questPos = i; break; }
        }
    }

    if (questPos < 0) {
        Console.WriteLine("  ERREUR: QUST non trouve");
    } else {
        int questDataStart = questPos + 24;
        uint questDataSize = BitConverter.ToUInt32(espBytes, questPos + 4);
        int questDataEnd = questDataStart + (int)questDataSize;

        // We'll collect all insertions as (position, bytesToInsert) then apply from end to start
        var insertions = new List<(int pos, byte[] data)>();

        // 1. Fix DNAM: find "DNAM\x00\x00" (empty DNAM) within QUST record
        var dnamEmpty = new byte[] { (byte)'D', (byte)'N', (byte)'A', (byte)'M', 0x00, 0x00 };
        int dnamPos = FindPattern(espBytes, dnamEmpty, questDataStart);
        if (dnamPos >= 0 && dnamPos < questDataEnd) {
            // Build proper DNAM: sig(4) + size(2) + data(12) = 18 bytes total
            // Replaces: sig(4) + size(2) + data(0) = 6 bytes
            // So we insert 12 bytes of DNAM data after the size field
            var dnamData = new byte[12];
            // Flags: uint16 = 0x0011 (Start Game Enabled + bit 4 required)
            dnamData[0] = 0x11; dnamData[1] = 0x00;
            // Priority: uint8 = 50
            dnamData[2] = 50;
            // Form Version: uint8 = 44 (SSE)
            dnamData[3] = 44;
            // Unknown: 4 bytes = 0
            // Type: uint32 = 0 (None)
            // (already zero from array init)

            // Update the size field from 0 to 12
            espBytes[dnamPos + 4] = 0x0C; // 12 in little-endian low byte
            espBytes[dnamPos + 5] = 0x00;

            // Insert 12 bytes of data after the size field (at dnamPos + 6)
            insertions.Add((dnamPos + 6, dnamData));
            Console.WriteLine($"  DNAM fixe: 0 -> 12 octets (Start Game Enabled, priority=50)");
        } else {
            Console.WriteLine("  WARN: DNAM vide non trouve");
        }

        // 2. Add FNAM to aliases + ALPC (package) to Traveler alias
        var aledMarker = new byte[] { (byte)'A', (byte)'L', (byte)'E', (byte)'D', 0x00, 0x00 };

        // First ALED = DstMarker alias: FNAM = 0x02 (Optional flag)
        var fnamOptional = new byte[] {
            (byte)'F', (byte)'N', (byte)'A', (byte)'M',
            0x04, 0x00,  // data size = 4
            0x02, 0x00, 0x00, 0x00  // flags = Optional (bit 1)
        };

        // Second ALED = Traveler alias: FNAM = 0x00 + ALPC (package list)
        var fnamNormal = new byte[] {
            (byte)'F', (byte)'N', (byte)'A', (byte)'M',
            0x04, 0x00,
            0x00, 0x00, 0x00, 0x00
        };
        // ALPC = package attached to alias (FormID of our Travel package)
        var alpcSubrecord = new byte[] {
            (byte)'A', (byte)'L', (byte)'P', (byte)'C',
            0x04, 0x00,  // data size = 4
            0x01, 0x08, 0x00, 0x01  // FormID 0x01000801 (TravelPackage)
        };
        // ALPC for HorseRef alias: TravelPackageHorse FormID 0x01000812
        var alpcHorseSubrecord = new byte[] {
            (byte)'A', (byte)'L', (byte)'P', (byte)'C',
            0x04, 0x00,  // data size = 4
            0x12, 0x08, 0x00, 0x01  // FormID 0x01000812 (TravelPackageHorse)
        };

        int searchFrom = questDataStart;
        int aliasIndex = 0;
        while (true) {
            int aledPos = FindPattern(espBytes, aledMarker, searchFrom);
            if (aledPos < 0 || aledPos >= questDataEnd) break;

            if (aliasIndex == 0) {
                // DstMarker: Optional flag
                insertions.Add((aledPos, fnamOptional));
                Console.WriteLine("  DstMarker: FNAM=Optional");
            } else if (aliasIndex == 1) {
                // Traveler: normal flags + attach Travel package
                // Insert FNAM + ALPC before ALED (ALPC first, then FNAM, but we insert from end)
                // Actually both go before ALED, order: FNAM then ALPC
                var travelerData = new byte[fnamNormal.Length + alpcSubrecord.Length];
                Array.Copy(fnamNormal, 0, travelerData, 0, fnamNormal.Length);
                Array.Copy(alpcSubrecord, 0, travelerData, fnamNormal.Length, alpcSubrecord.Length);
                insertions.Add((aledPos, travelerData));
                Console.WriteLine("  Traveler: FNAM + ALPC (TravelPackage attached)");
            } else if (aliasIndex == 2) {
                // HorseRef: Optional flag + attach TravelPackageHorse
                // Same pattern as Traveler but with the horse package and Optional fill rule
                var horseData = new byte[fnamOptional.Length + alpcHorseSubrecord.Length];
                Array.Copy(fnamOptional, 0, horseData, 0, fnamOptional.Length);
                Array.Copy(alpcHorseSubrecord, 0, horseData, fnamOptional.Length, alpcHorseSubrecord.Length);
                insertions.Add((aledPos, horseData));
                Console.WriteLine("  HorseRef: FNAM=Optional + ALPC (TravelPackageHorse attached)");
            }
            aliasIndex++;
            searchFrom = aledPos + 6;
        }

        // Apply insertions from end to start (so positions stay valid)
        insertions.Sort((a, b) => b.pos.CompareTo(a.pos));
        int totalInserted = 0;
        foreach (var (pos, data) in insertions) {
            var newEsp = new byte[espBytes.Length + data.Length];
            Array.Copy(espBytes, 0, newEsp, 0, pos);
            Array.Copy(data, 0, newEsp, pos, data.Length);
            Array.Copy(espBytes, pos, newEsp, pos + data.Length, espBytes.Length - pos);
            espBytes = newEsp;
            totalInserted += data.Length;
        }

        if (totalInserted > 0) {
            // Update QUST record dataSize
            uint newQuestDataSize = questDataSize + (uint)totalInserted;
            var dsBytes = BitConverter.GetBytes(newQuestDataSize);
            Array.Copy(dsBytes, 0, espBytes, questPos + 4, 4);
            Console.WriteLine($"  QUST dataSize: {questDataSize} -> {newQuestDataSize} (+{totalInserted})");

            File.WriteAllBytes(outputPath, espBytes);
            Console.WriteLine($"  ESP apres DNAM/FNAM fix: {espBytes.Length} octets");
        }
    }
}

// ============================================================
// POST-PATCH 2b-MCM: Fix MCM Quest (VMAD + DNAM + alias FNAM)
// SkyrimTTS_MCMQuest (FormID 0x809)
// ============================================================
Console.WriteLine("\nCorrection MCM Quest (VMAD, DNAM, FNAM)...");
{
    var espBytes = File.ReadAllBytes(outputPath);

    // Helper: find byte pattern
    int FindPatternMcm(byte[] data, byte[] pattern, int startFrom) {
        for (int i = startFrom; i <= data.Length - pattern.Length; i++) {
            bool match = true;
            for (int j = 0; j < pattern.Length; j++) {
                if (data[i + j] != pattern[j]) { match = false; break; }
            }
            if (match) return i;
        }
        return -1;
    }

    // Find MCM QUST record (FormID 0x01000809)
    int mcmQuestPos = -1;
    for (int i = 0; i < espBytes.Length - 16; i++) {
        if (espBytes[i] == (byte)'Q' && espBytes[i+1] == (byte)'U' &&
            espBytes[i+2] == (byte)'S' && espBytes[i+3] == (byte)'T') {
            if (i >= 8 && espBytes[i-8] == (byte)'G' && espBytes[i-7] == (byte)'R' &&
                espBytes[i-6] == (byte)'U' && espBytes[i-5] == (byte)'P') continue;
            uint fid = BitConverter.ToUInt32(espBytes, i + 12);
            if (fid == 0x01000809) { mcmQuestPos = i; break; }
        }
    }

    if (mcmQuestPos < 0) {
        Console.WriteLine("  ERREUR: MCM QUST record non trouve");
    } else {
        Console.WriteLine($"  MCM QUST trouve a offset {mcmQuestPos}");
        int mcmDataStart = mcmQuestPos + 24;
        uint mcmDataSize = BitConverter.ToUInt32(espBytes, mcmQuestPos + 4);
        int mcmDataEnd = mcmDataStart + (int)mcmDataSize;

        var insertions = new List<(int pos, byte[] data)>();

        // === 1. Fix DNAM: empty -> 12 bytes (Start Game Enabled, priority=0) ===
        var dnamEmpty = new byte[] { (byte)'D', (byte)'N', (byte)'A', (byte)'M', 0x00, 0x00 };
        int dnamPos = FindPatternMcm(espBytes, dnamEmpty, mcmDataStart);
        if (dnamPos >= 0 && dnamPos < mcmDataEnd) {
            var dnamData = new byte[12];
            dnamData[0] = 0x11; dnamData[1] = 0x00;  // Flags: Start Game Enabled
            dnamData[2] = 0;                           // Priority: 0
            dnamData[3] = 44;                          // Form Version: 44 (SSE)
            espBytes[dnamPos + 4] = 0x0C;
            espBytes[dnamPos + 5] = 0x00;
            insertions.Add((dnamPos + 6, dnamData));
            Console.WriteLine("  MCM DNAM fixe (Start Game Enabled, priority=0)");
        }

        // === 2. Add FNAM to PlayerAlias (before ALED) ===
        var aledMarker = new byte[] { (byte)'A', (byte)'L', (byte)'E', (byte)'D', 0x00, 0x00 };
        int aledPos = FindPatternMcm(espBytes, aledMarker, mcmDataStart);
        if (aledPos >= 0 && aledPos < mcmDataEnd) {
            var fnamNormal = new byte[] {
                (byte)'F', (byte)'N', (byte)'A', (byte)'M',
                0x04, 0x00,
                0x00, 0x00, 0x00, 0x00  // flags = 0
            };
            insertions.Add((aledPos, fnamNormal));
            Console.WriteLine("  MCM PlayerAlias: FNAM ajoute");
        }

        // === 3. Inject VMAD after EDID ===
        // Build VMAD for MCM quest:
        //   Script: SkyrimTTS_MCM (0 properties)
        //   Fragments: 0
        //   Alias scripts: 1 (SKI_PlayerLoadGameAlias on alias 0, 0 properties)
        using (var vmadMs = new MemoryStream()) {
            var vw = new BinaryWriter(vmadMs);

            // VMAD header
            vw.Write((Int16)5);    // Version
            vw.Write((Int16)2);    // Object Format v2

            // Quest script count = 1
            vw.Write((UInt16)1);

            // Script: SkyrimTTS_MCM
            var mcmScriptName = System.Text.Encoding.UTF8.GetBytes("SkyrimTTS_MCM");
            vw.Write((UInt16)mcmScriptName.Length);
            vw.Write(mcmScriptName);
            vw.Write((byte)0);    // Flags: 0 = Local
            vw.Write((UInt16)0);  // Property count = 0

            // Quest fragments: unknown=2, fragmentCount=0, fileName empty
            vw.Write((byte)2);    // Unknown (always 2 in SSE)
            vw.Write((UInt16)0);  // Fragment count = 0
            vw.Write((UInt16)0);  // fileName length = 0

            // Alias scripts: count = 1 (SKI_PlayerLoadGameAlias on alias 0)
            vw.Write((UInt16)1);

            // Alias entry: PlayerAlias (alias 0)
            vw.Write((UInt16)0);           // Unused
            vw.Write((Int16)0);            // Alias ID = 0 (PlayerAlias)
            vw.Write((UInt32)0x01000809);  // FormID = MCM quest

            // Alias VMAD header (nested)
            vw.Write((Int16)5);    // Version
            vw.Write((Int16)2);    // Object Format v2

            // Alias script count = 1
            vw.Write((UInt16)1);

            // Script: SKI_PlayerLoadGameAlias
            var aliasScript = System.Text.Encoding.UTF8.GetBytes("SKI_PlayerLoadGameAlias");
            vw.Write((UInt16)aliasScript.Length);
            vw.Write(aliasScript);
            vw.Write((byte)0);    // Flags: 0 = Local
            vw.Write((UInt16)0);  // Property count = 0

            var vmadData = vmadMs.ToArray();

            // Build VMAD subrecord
            using (var subMs = new MemoryStream()) {
                var subBw = new BinaryWriter(subMs);
                subBw.Write(System.Text.Encoding.ASCII.GetBytes("VMAD"));
                subBw.Write((UInt16)vmadData.Length);
                subBw.Write(vmadData);
                var vmadSubrecord = subMs.ToArray();

                // Find EDID end in MCM quest
                if (espBytes[mcmDataStart] == (byte)'E' && espBytes[mcmDataStart+1] == (byte)'D' &&
                    espBytes[mcmDataStart+2] == (byte)'I' && espBytes[mcmDataStart+3] == (byte)'D') {
                    ushort edidSize = BitConverter.ToUInt16(espBytes, mcmDataStart + 4);
                    int vmadInsertPos = mcmDataStart + 6 + edidSize;
                    insertions.Add((vmadInsertPos, vmadSubrecord));
                    Console.WriteLine($"  MCM VMAD injecte ({vmadData.Length} octets)");
                } else {
                    Console.WriteLine("  ERREUR: MCM first subrecord is not EDID!");
                }
            }
        }

        // Apply insertions from end to start
        insertions.Sort((a, b) => b.pos.CompareTo(a.pos));
        int totalInserted = 0;
        foreach (var (pos, data) in insertions) {
            var newEsp = new byte[espBytes.Length + data.Length];
            Array.Copy(espBytes, 0, newEsp, 0, pos);
            Array.Copy(data, 0, newEsp, pos, data.Length);
            Array.Copy(espBytes, pos, newEsp, pos + data.Length, espBytes.Length - pos);
            espBytes = newEsp;
            totalInserted += data.Length;
        }

        if (totalInserted > 0) {
            // Update MCM QUST record dataSize
            uint newMcmDataSize = mcmDataSize + (uint)totalInserted;
            var dsBytes = BitConverter.GetBytes(newMcmDataSize);
            Array.Copy(dsBytes, 0, espBytes, mcmQuestPos + 4, 4);
            Console.WriteLine($"  MCM QUST dataSize: {mcmDataSize} -> {newMcmDataSize} (+{totalInserted})");

            File.WriteAllBytes(outputPath, espBytes);
            Console.WriteLine($"  ESP apres MCM fix: {espBytes.Length} octets");
        }
    }
}

// ============================================================
// POST-PATCH 2b-MOUNTED: Fix Mounted Quest (DNAM + alias FNAM + ALPC)
// SkyrimTTS_MountedAutoWalkQuest (FormID 0x813)
// 3 aliases: MountedDstMarker (Optional), MountedTraveler (Normal+ALPC),
//            MountedHorse (Optional+ALPC)
// DNAM: Start Game Disabled (we Start it via script), no Run Once flag
// ============================================================
Console.WriteLine("\nCorrection Mounted Quest (DNAM, FNAM, ALPC)...");
{
    var espBytes = File.ReadAllBytes(outputPath);

    int FindPatternMounted(byte[] data, byte[] pattern, int startFrom) {
        for (int i = startFrom; i <= data.Length - pattern.Length; i++) {
            bool match = true;
            for (int j = 0; j < pattern.Length; j++) {
                if (data[i + j] != pattern[j]) { match = false; break; }
            }
            if (match) return i;
        }
        return -1;
    }

    // Find Mounted QUST record (FormID 0x01000813)
    int mQuestPos = -1;
    for (int i = 0; i < espBytes.Length - 16; i++) {
        if (espBytes[i] == (byte)'Q' && espBytes[i+1] == (byte)'U' &&
            espBytes[i+2] == (byte)'S' && espBytes[i+3] == (byte)'T') {
            if (i >= 8 && espBytes[i-8] == (byte)'G' && espBytes[i-7] == (byte)'R' &&
                espBytes[i-6] == (byte)'U' && espBytes[i-5] == (byte)'P') continue;
            uint fid = BitConverter.ToUInt32(espBytes, i + 12);
            if (fid == 0x01000813) { mQuestPos = i; break; }
        }
    }

    if (mQuestPos < 0) {
        Console.WriteLine("  ERREUR: Mounted QUST record non trouve");
    } else {
        Console.WriteLine($"  Mounted QUST trouve a offset {mQuestPos}");
        int mDataStart = mQuestPos + 24;
        uint mDataSize = BitConverter.ToUInt32(espBytes, mQuestPos + 4);
        int mDataEnd = mDataStart + (int)mDataSize;

        var insertions = new List<(int pos, byte[] data)>();

        // === 1. Fix DNAM: empty -> 12 bytes ===
        // Flags: 0x0000 = NOT Start Game Enabled, NOT Run Once
        // (we want to be able to Stop/Start it multiple times via script)
        var dnamEmpty = new byte[] { (byte)'D', (byte)'N', (byte)'A', (byte)'M', 0x00, 0x00 };
        int dnamPos = FindPatternMounted(espBytes, dnamEmpty, mDataStart);
        if (dnamPos >= 0 && dnamPos < mDataEnd) {
            var dnamData = new byte[12];
            dnamData[0] = 0x00; dnamData[1] = 0x00;  // Flags: 0 (no Start Game Enabled, no Run Once)
            dnamData[2] = 50;                           // Priority: 50
            dnamData[3] = 44;                           // Form Version: 44 (SSE)
            // Rest = zeros (Type = None)
            espBytes[dnamPos + 4] = 0x0C;
            espBytes[dnamPos + 5] = 0x00;
            insertions.Add((dnamPos + 6, dnamData));
            Console.WriteLine("  Mounted DNAM fixe (NOT Start Game Enabled, allows restart)");
        }

        // === 2. Add FNAM + ALPC to aliases ===
        var aledMarker = new byte[] { (byte)'A', (byte)'L', (byte)'E', (byte)'D', 0x00, 0x00 };

        // FNAM Optional (4 bytes)
        var fnamOptional = new byte[] {
            (byte)'F', (byte)'N', (byte)'A', (byte)'M',
            0x04, 0x00,
            0x02, 0x00, 0x00, 0x00  // flags = Optional (bit 1)
        };
        // FNAM Normal (4 bytes)
        var fnamNormal = new byte[] {
            (byte)'F', (byte)'N', (byte)'A', (byte)'M',
            0x04, 0x00,
            0x00, 0x00, 0x00, 0x00
        };
        // ALPC for MountedTraveler: TravelPackage 0x01000814
        var alpcMountedTraveler = new byte[] {
            (byte)'A', (byte)'L', (byte)'P', (byte)'C',
            0x04, 0x00,
            0x14, 0x08, 0x00, 0x01  // FormID 0x01000814
        };
        // ALPC for MountedHorse: TravelPackage 0x01000815
        var alpcMountedHorse = new byte[] {
            (byte)'A', (byte)'L', (byte)'P', (byte)'C',
            0x04, 0x00,
            0x15, 0x08, 0x00, 0x01  // FormID 0x01000815
        };

        int searchFrom = mDataStart;
        int aliasIndex = 0;
        while (true) {
            int aledPos = FindPatternMounted(espBytes, aledMarker, searchFrom);
            if (aledPos < 0 || aledPos >= mDataEnd) break;

            if (aliasIndex == 0) {
                // MountedDstMarker: Optional flag, no ALPC
                insertions.Add((aledPos, fnamOptional));
                Console.WriteLine("  Mounted MountedDstMarker: FNAM=Optional");
            } else if (aliasIndex == 1) {
                // MountedTraveler: normal flags + ALPC TravelPackage 0x814
                var data = new byte[fnamNormal.Length + alpcMountedTraveler.Length];
                Array.Copy(fnamNormal, 0, data, 0, fnamNormal.Length);
                Array.Copy(alpcMountedTraveler, 0, data, fnamNormal.Length, alpcMountedTraveler.Length);
                insertions.Add((aledPos, data));
                Console.WriteLine("  Mounted MountedTraveler: FNAM + ALPC (PACK 0x814)");
            } else if (aliasIndex == 2) {
                // MountedHorse: Optional flag + ALPC TravelPackage 0x815
                var data = new byte[fnamOptional.Length + alpcMountedHorse.Length];
                Array.Copy(fnamOptional, 0, data, 0, fnamOptional.Length);
                Array.Copy(alpcMountedHorse, 0, data, fnamOptional.Length, alpcMountedHorse.Length);
                insertions.Add((aledPos, data));
                Console.WriteLine("  Mounted MountedHorse: FNAM=Optional + ALPC (PACK 0x815)");
            }
            aliasIndex++;
            searchFrom = aledPos + 6;
        }

        // Apply insertions from end to start
        insertions.Sort((a, b) => b.pos.CompareTo(a.pos));
        int totalInserted = 0;
        foreach (var (pos, data) in insertions) {
            var newEsp = new byte[espBytes.Length + data.Length];
            Array.Copy(espBytes, 0, newEsp, 0, pos);
            Array.Copy(data, 0, newEsp, pos, data.Length);
            Array.Copy(espBytes, pos, newEsp, pos + data.Length, espBytes.Length - pos);
            espBytes = newEsp;
            totalInserted += data.Length;
        }

        if (totalInserted > 0) {
            uint newMDataSize = mDataSize + (uint)totalInserted;
            var dsBytes = BitConverter.GetBytes(newMDataSize);
            Array.Copy(dsBytes, 0, espBytes, mQuestPos + 4, 4);
            Console.WriteLine($"  Mounted QUST dataSize: {mDataSize} -> {newMDataSize} (+{totalInserted})");

            File.WriteAllBytes(outputPath, espBytes);
            Console.WriteLine($"  ESP apres Mounted fix: {espBytes.Length} octets");
        }
    }
}

// ============================================================
// POST-PATCH 2c: Rebuild PACK as template-based Travel package
// Based on real Skyrim.esm Travel packages (template 0x00016FAA)
// ============================================================
Console.WriteLine("\nReconstruction du PACK Travel (template-based)...");
{
    var espBytes = File.ReadAllBytes(outputPath);

    // Find PACK record (FormID 0x01000801)
    int packPos = -1;
    for (int i = 0; i < espBytes.Length - 16; i++) {
        if (espBytes[i] == (byte)'P' && espBytes[i+1] == (byte)'A' &&
            espBytes[i+2] == (byte)'C' && espBytes[i+3] == (byte)'K') {
            if (i >= 8 && espBytes[i-8] == (byte)'G' && espBytes[i-7] == (byte)'R' &&
                espBytes[i-6] == (byte)'U' && espBytes[i-5] == (byte)'P') continue;
            uint fid = BitConverter.ToUInt32(espBytes, i + 12);
            if (fid == 0x01000801) { packPos = i; break; }
        }
    }

    if (packPos < 0) {
        Console.WriteLine("  ERREUR: PACK record non trouve");
    } else {
        uint oldDataSize = BitConverter.ToUInt32(espBytes, packPos + 4);
        Console.WriteLine($"  PACK trouve a offset {packPos}, dataSize={oldDataSize}");

        using var ms = new MemoryStream();
        var bw = new BinaryWriter(ms);

        void WriteStrSub(string sig, string value) {
            bw.Write(System.Text.Encoding.ASCII.GetBytes(sig));
            var valBytes = System.Text.Encoding.UTF8.GetBytes(value);
            bw.Write((UInt16)valBytes.Length);
            bw.Write(valBytes);
        }

        void WriteSubHdr(string sig, ushort size) {
            bw.Write(System.Text.Encoding.ASCII.GetBytes(sig));
            bw.Write(size);
        }

        // 1. EDID
        WriteStrSub("EDID", "SkyrimTTS_TravelPackage\0");

        // 2. PKDT (12 bytes) - matches real Skyrim Travel packages
        WriteSubHdr("PKDT", 12);
        bw.Write((uint)0x00042000);    // General Flags: Preferred Speed (bit 13) + Allow Swimming (bit 18)
        bw.Write((byte)18);            // Type: Package (template-based)
        bw.Write((byte)0);             // Interrupt Override: None
        bw.Write((byte)2);             // Preferred Speed: Run
        bw.Write((byte)0);             // Unknown
        bw.Write((ushort)0xFFFF);      // Interrupt Flags: all enabled (like real Travel)
        bw.Write((ushort)0);           // Unknown

        // 3. PSDT (12 bytes): always active
        WriteSubHdr("PSDT", 12);
        bw.Write((sbyte)-1);   // Month
        bw.Write((sbyte)-1);   // Day of week (Any)
        bw.Write((byte)0);     // Date
        bw.Write((sbyte)-1);   // Hour
        bw.Write((sbyte)-1);   // Minute
        bw.Write(new byte[3]); // Unused
        bw.Write((int)0);      // Duration

        // 4. CTDA - Condition: GetSitting == 0 (don't run when using furniture)
        WriteSubHdr("CTDA", 32);
        bw.Write((byte)0x00);         // Type: Equal to, AND
        bw.Write(new byte[3]);        // Unused
        bw.Write(0.0f);               // Comparison Value: 0.0 (not sitting)
        bw.Write((ushort)159);        // Function: GetSitting (index 159)
        bw.Write((ushort)0);          // Unused
        bw.Write((uint)0);            // Param1: none
        bw.Write((uint)0);            // Param2: none
        bw.Write((uint)0);            // Run On: Subject
        bw.Write((uint)0);            // Reference: none
        bw.Write((int)-1);            // Param3: -1

        // 4b. CTDA - Condition: IsInDialogueWithPlayer == 0
        WriteSubHdr("CTDA", 32);
        bw.Write((byte)0x00);         // Type: Equal to, AND
        bw.Write(new byte[3]);        // Unused
        bw.Write(0.0f);               // Comparison Value: 0.0 (not in dialogue)
        bw.Write((ushort)249);        // Function: IsInDialogueWithPlayer (index 249)
        bw.Write((ushort)0);          // Unused
        bw.Write((uint)0);            // Param1: none
        bw.Write((uint)0);            // Param2: none
        bw.Write((uint)0);            // Run On: Subject
        bw.Write((uint)0);            // Reference: none
        bw.Write((int)-1);            // Param3: -1

        // 4c. CTDA - Condition: IsInScene == 0
        WriteSubHdr("CTDA", 32);
        bw.Write((byte)0x00);         // Type: Equal to, AND
        bw.Write(new byte[3]);        // Unused
        bw.Write(0.0f);               // Comparison Value: 0.0 (not in scene)
        bw.Write((ushort)590);        // Function: IsInScene (index 590)
        bw.Write((ushort)0);          // Unused
        bw.Write((uint)0);            // Param1: none
        bw.Write((uint)0);            // Param2: none
        bw.Write((uint)0);            // Run On: Subject
        bw.Write((uint)0);            // Reference: none
        bw.Write((int)-1);            // Param3: -1

        // 5. QNAM - Owner Quest (tells package where to resolve alias references)
        WriteSubHdr("QNAM", 4);
        bw.Write((uint)0x01000800);   // Our quest FormID

        // 5. PKCU - references Skyrim's Travel template (0x00016FAA)
        WriteSubHdr("PKCU", 12);
        bw.Write((uint)3);            // Data Input Count = 3 (Location + 2 Bools)
        bw.Write((uint)0x00016FAA);   // Package Template = Travel (Skyrim.esm)
        bw.Write((uint)3);            // Version Counter = 3

        // 5. Package Data - 3 Data Input Values (matching Travel template)
        // Input 0: Location (destination = DstMarker alias)
        WriteStrSub("ANAM", "Location\0");
        WriteSubHdr("PLDT", 12);
        bw.Write((int)8);     // Type: Alias (reference)
        bw.Write((int)0);     // Alias ID: 0 = DstMarker
        bw.Write((int)0);     // Radius: 0

        // Input 1: Bool (Ride Horse if possible? = FALSE)
        // We removed this flag because the new architecture requires the
        // player to manually mount the horse before launching the autowalk.
        // The mounted mode uses a separate quest with its own packages.
        // This player package is now strictly foot-only.
        WriteStrSub("ANAM", "Bool\0");
        WriteSubHdr("CNAM", 1);
        bw.Write((byte)0);    // FALSE - foot mode only

        // Input 2: Bool (Prefer Preferred Path? = false)
        WriteStrSub("ANAM", "Bool\0");
        WriteSubHdr("CNAM", 1);
        bw.Write((byte)0);    // False

        // 6. UNAM index mappings (3 entries, matching template)
        WriteSubHdr("UNAM", 1);
        bw.Write((byte)0);
        WriteSubHdr("UNAM", 1);
        bw.Write((byte)2);
        WriteSubHdr("UNAM", 1);
        bw.Write((byte)4);

        // 7. XNAM marker
        WriteSubHdr("XNAM", 1);
        bw.Write((byte)5);

        // 8. NO Procedure Tree (template provides it!)

        // 9. Event handlers - each needs POBA/POEA/POCA + INAM + PDTO
        // OnBegin
        WriteSubHdr("POBA", 0);
        WriteSubHdr("INAM", 4);
        bw.Write((uint)0);            // Idle: NULL
        WriteSubHdr("PDTO", 8);
        bw.Write((int)0);             // Type: Topic Ref
        bw.Write((uint)0);            // Value: NULL

        // OnEnd
        WriteSubHdr("POEA", 0);
        WriteSubHdr("INAM", 4);
        bw.Write((uint)0);
        WriteSubHdr("PDTO", 8);
        bw.Write((int)0);
        bw.Write((uint)0);

        // OnChange
        WriteSubHdr("POCA", 0);
        WriteSubHdr("INAM", 4);
        bw.Write((uint)0);
        WriteSubHdr("PDTO", 8);
        bw.Write((int)0);
        bw.Write((uint)0);

        var newSubrecords = ms.ToArray();
        Console.WriteLine($"  Nouveaux subrecords: {newSubrecords.Length} octets");

        // Replace old subrecords in the ESP
        int oldSubStart = packPos + 24;
        int oldSubEnd = oldSubStart + (int)oldDataSize;
        int sizeDiff = newSubrecords.Length - (int)oldDataSize;

        var newEsp = new byte[espBytes.Length + sizeDiff];
        Array.Copy(espBytes, 0, newEsp, 0, oldSubStart);
        Array.Copy(newSubrecords, 0, newEsp, oldSubStart, newSubrecords.Length);
        Array.Copy(espBytes, oldSubEnd, newEsp, oldSubStart + newSubrecords.Length, espBytes.Length - oldSubEnd);

        // Update record dataSize
        var dsBytes = BitConverter.GetBytes((uint)newSubrecords.Length);
        Array.Copy(dsBytes, 0, newEsp, packPos + 4, 4);

        File.WriteAllBytes(outputPath, newEsp);
        Console.WriteLine($"  PACK dataSize: {oldDataSize} -> {newSubrecords.Length}");
        Console.WriteLine($"  ESP apres PACK fix: {newEsp.Length} octets");
    }
}

// ============================================================
// POST-PATCH 2c2: Rebuild PACK HORSE (FormID 0x812) as Travel template
// Same structure as the player Travel package but:
//  - No CTDA conditions (horses are "sitting" when ridden, GetSitting==0
//    would always fail)
//  - "Ride Horse if possible" = FALSE (the horse can't ride another horse)
//  - Targets the same DstMarker alias
// ============================================================
Console.WriteLine("\nReconstruction du PACK Travel HORSE...");
{
    var espBytes = File.ReadAllBytes(outputPath);

    // Find PACK record (FormID 0x01000812)
    int packPos = -1;
    for (int i = 0; i < espBytes.Length - 16; i++) {
        if (espBytes[i] == (byte)'P' && espBytes[i+1] == (byte)'A' &&
            espBytes[i+2] == (byte)'C' && espBytes[i+3] == (byte)'K') {
            if (i >= 8 && espBytes[i-8] == (byte)'G' && espBytes[i-7] == (byte)'R' &&
                espBytes[i-6] == (byte)'U' && espBytes[i-5] == (byte)'P') continue;
            uint fid = BitConverter.ToUInt32(espBytes, i + 12);
            if (fid == 0x01000812) { packPos = i; break; }
        }
    }

    if (packPos < 0) {
        Console.WriteLine("  ERREUR: PACK HORSE record non trouve");
    } else {
        uint oldDataSize = BitConverter.ToUInt32(espBytes, packPos + 4);
        Console.WriteLine($"  PACK HORSE trouve a offset {packPos}, dataSize={oldDataSize}");

        using var ms = new MemoryStream();
        var bw = new BinaryWriter(ms);

        void WriteStrSubH(string sig, string value) {
            bw.Write(System.Text.Encoding.ASCII.GetBytes(sig));
            var valBytes = System.Text.Encoding.UTF8.GetBytes(value);
            bw.Write((UInt16)valBytes.Length);
            bw.Write(valBytes);
        }

        void WriteSubHdrH(string sig, ushort size) {
            bw.Write(System.Text.Encoding.ASCII.GetBytes(sig));
            bw.Write(size);
        }

        // 1. EDID
        WriteStrSubH("EDID", "SkyrimTTS_HorseTravelPackage\0");

        // 2. PKDT (12 bytes)
        WriteSubHdrH("PKDT", 12);
        bw.Write((uint)0x00042000);    // General Flags: Preferred Speed (bit 13) + Allow Swimming (bit 18)
        bw.Write((byte)18);            // Type: Package (template-based)
        bw.Write((byte)0);             // Interrupt Override: None
        bw.Write((byte)2);             // Preferred Speed: Run
        bw.Write((byte)0);             // Unknown
        bw.Write((ushort)0xFFFF);      // Interrupt Flags: all enabled
        bw.Write((ushort)0);           // Unknown

        // 3. PSDT (12 bytes): always active
        WriteSubHdrH("PSDT", 12);
        bw.Write((sbyte)-1);   // Month
        bw.Write((sbyte)-1);   // Day of week (Any)
        bw.Write((byte)0);     // Date
        bw.Write((sbyte)-1);   // Hour
        bw.Write((sbyte)-1);   // Minute
        bw.Write(new byte[3]); // Unused
        bw.Write((int)0);      // Duration

        // === NO CTDA CONDITIONS for the horse package ===
        // GetSitting==0 would block on a ridden horse since the horse's
        // sit state is non-zero when carrying a rider. We want the package
        // to keep running while the player rides.

        // 5. QNAM - Owner Quest
        WriteSubHdrH("QNAM", 4);
        bw.Write((uint)0x01000800);   // Our quest FormID

        // 6. PKCU - Travel template reference
        WriteSubHdrH("PKCU", 12);
        bw.Write((uint)3);            // Data Input Count = 3 (Location + 2 Bools)
        bw.Write((uint)0x00016FAA);   // Package Template = Travel (Skyrim.esm)
        bw.Write((uint)3);            // Version Counter

        // 7. Package Data - 3 Data Input Values
        // Input 0: Location (destination = DstMarker alias)
        WriteStrSubH("ANAM", "Location\0");
        WriteSubHdrH("PLDT", 12);
        bw.Write((int)8);     // Type: Alias (reference)
        bw.Write((int)0);     // Alias ID: 0 = DstMarker
        bw.Write((int)0);     // Radius: 0

        // Input 1: Bool (Ride Horse if possible? = FALSE)
        // The horse itself can't ride another horse - this MUST be false.
        WriteStrSubH("ANAM", "Bool\0");
        WriteSubHdrH("CNAM", 1);
        bw.Write((byte)0);    // FALSE

        // Input 2: Bool (Prefer Preferred Path? = false)
        WriteStrSubH("ANAM", "Bool\0");
        WriteSubHdrH("CNAM", 1);
        bw.Write((byte)0);    // False

        // 8. UNAM index mappings
        WriteSubHdrH("UNAM", 1);
        bw.Write((byte)0);
        WriteSubHdrH("UNAM", 1);
        bw.Write((byte)2);
        WriteSubHdrH("UNAM", 1);
        bw.Write((byte)4);

        // 9. XNAM marker
        WriteSubHdrH("XNAM", 1);
        bw.Write((byte)5);

        // 10. Event handlers - OnBegin / OnEnd / OnChange
        WriteSubHdrH("POBA", 0);
        WriteSubHdrH("INAM", 4);
        bw.Write((uint)0);
        WriteSubHdrH("PDTO", 8);
        bw.Write((int)0);
        bw.Write((uint)0);

        WriteSubHdrH("POEA", 0);
        WriteSubHdrH("INAM", 4);
        bw.Write((uint)0);
        WriteSubHdrH("PDTO", 8);
        bw.Write((int)0);
        bw.Write((uint)0);

        WriteSubHdrH("POCA", 0);
        WriteSubHdrH("INAM", 4);
        bw.Write((uint)0);
        WriteSubHdrH("PDTO", 8);
        bw.Write((int)0);
        bw.Write((uint)0);

        var newSubrecords = ms.ToArray();
        Console.WriteLine($"  Nouveaux subrecords HORSE: {newSubrecords.Length} octets");

        // Replace old subrecords
        int oldSubStart = packPos + 24;
        int oldSubEnd = oldSubStart + (int)oldDataSize;
        int sizeDiff = newSubrecords.Length - (int)oldDataSize;

        var newEsp = new byte[espBytes.Length + sizeDiff];
        Array.Copy(espBytes, 0, newEsp, 0, oldSubStart);
        Array.Copy(newSubrecords, 0, newEsp, oldSubStart, newSubrecords.Length);
        Array.Copy(espBytes, oldSubEnd, newEsp, oldSubStart + newSubrecords.Length, espBytes.Length - oldSubEnd);

        // Update record dataSize
        var dsBytes = BitConverter.GetBytes((uint)newSubrecords.Length);
        Array.Copy(dsBytes, 0, newEsp, packPos + 4, 4);

        File.WriteAllBytes(outputPath, newEsp);
        Console.WriteLine($"  PACK HORSE dataSize: {oldDataSize} -> {newSubrecords.Length}");
        Console.WriteLine($"  ESP apres PACK HORSE fix: {newEsp.Length} octets");
    }
}

// ============================================================
// POST-PATCH 2c3: Rebuild PACK MOUNTED PLAYER (FormID 0x814)
// Same as PACK 0x801 but :
//  - QNAM = 0x01000813 (mounted quest)
//  - Location alias = 0 (MountedDstMarker)
//  - "Ride Horse if possible" = FALSE (player is already manually mounted)
// ============================================================
Console.WriteLine("\nReconstruction du PACK Travel MOUNTED PLAYER...");
{
    var espBytes = File.ReadAllBytes(outputPath);

    int packPos = -1;
    for (int i = 0; i < espBytes.Length - 16; i++) {
        if (espBytes[i] == (byte)'P' && espBytes[i+1] == (byte)'A' &&
            espBytes[i+2] == (byte)'C' && espBytes[i+3] == (byte)'K') {
            if (i >= 8 && espBytes[i-8] == (byte)'G' && espBytes[i-7] == (byte)'R' &&
                espBytes[i-6] == (byte)'U' && espBytes[i-5] == (byte)'P') continue;
            uint fid = BitConverter.ToUInt32(espBytes, i + 12);
            if (fid == 0x01000814) { packPos = i; break; }
        }
    }

    if (packPos < 0) {
        Console.WriteLine("  ERREUR: PACK MOUNTED PLAYER non trouve");
    } else {
        uint oldDataSize = BitConverter.ToUInt32(espBytes, packPos + 4);

        using var ms = new MemoryStream();
        var bw = new BinaryWriter(ms);

        void WriteStrSubMP(string sig, string value) {
            bw.Write(System.Text.Encoding.ASCII.GetBytes(sig));
            var valBytes = System.Text.Encoding.UTF8.GetBytes(value);
            bw.Write((UInt16)valBytes.Length);
            bw.Write(valBytes);
        }
        void WriteSubHdrMP(string sig, ushort size) {
            bw.Write(System.Text.Encoding.ASCII.GetBytes(sig));
            bw.Write(size);
        }

        // 1. EDID
        WriteStrSubMP("EDID", "SkyrimTTS_MountedTravelPackagePlayer\0");

        // 2. PKDT
        WriteSubHdrMP("PKDT", 12);
        bw.Write((uint)0x00042000);    // Preferred Speed (bit 13) + Allow Swimming (bit 18)
        bw.Write((byte)18);            // Type: Package (template-based)
        bw.Write((byte)0);             // Interrupt Override: None
        bw.Write((byte)2);             // Preferred Speed: Run
        bw.Write((byte)0);             // Unknown
        bw.Write((ushort)0xFFFF);      // Interrupt Flags
        bw.Write((ushort)0);           // Unknown

        // 3. PSDT
        WriteSubHdrMP("PSDT", 12);
        bw.Write((sbyte)-1); bw.Write((sbyte)-1); bw.Write((byte)0);
        bw.Write((sbyte)-1); bw.Write((sbyte)-1); bw.Write(new byte[3]); bw.Write((int)0);

        // 4. CTDA - GetSitting == 0 (don't run when in furniture). Player on
        // a mounted horse has GetSitting = riding (non-zero), so this would
        // BLOCK execution. We DROP this condition for the mounted player package.
        // (No CTDA at all)

        // 5. QNAM - Owner Quest = mounted quest (0x813)
        WriteSubHdrMP("QNAM", 4);
        bw.Write((uint)0x01000813);

        // 6. PKCU
        WriteSubHdrMP("PKCU", 12);
        bw.Write((uint)3);            // Data Input Count
        bw.Write((uint)0x00016FAA);   // Travel template
        bw.Write((uint)3);            // Version Counter

        // 7. Package Data
        // Input 0: Location (MountedDstMarker = alias 0 of mounted quest)
        WriteStrSubMP("ANAM", "Location\0");
        WriteSubHdrMP("PLDT", 12);
        bw.Write((int)8);     // Type: Alias
        bw.Write((int)0);     // Alias 0 = MountedDstMarker
        bw.Write((int)0);     // Radius

        // Input 1: Bool (Ride Horse if possible? = TRUE)
        // CRITICAL: must be TRUE. We pre-check bIsRiding before launching,
        // so the engine never needs to MoveTo to mount. With TRUE, the
        // engine sees "player already on horse" and lets the horse package
        // do the movement. With FALSE, the engine dismounts the player to
        // execute a foot Travel, breaking everything.
        WriteStrSubMP("ANAM", "Bool\0");
        WriteSubHdrMP("CNAM", 1);
        bw.Write((byte)1);    // TRUE - keep player mounted

        // Input 2: Bool (Prefer Preferred Path? = false)
        WriteStrSubMP("ANAM", "Bool\0");
        WriteSubHdrMP("CNAM", 1);
        bw.Write((byte)0);

        // 8. UNAM index mappings
        WriteSubHdrMP("UNAM", 1); bw.Write((byte)0);
        WriteSubHdrMP("UNAM", 1); bw.Write((byte)2);
        WriteSubHdrMP("UNAM", 1); bw.Write((byte)4);

        // 9. XNAM marker
        WriteSubHdrMP("XNAM", 1); bw.Write((byte)5);

        // 10. Event handlers
        WriteSubHdrMP("POBA", 0);
        WriteSubHdrMP("INAM", 4); bw.Write((uint)0);
        WriteSubHdrMP("PDTO", 8); bw.Write((int)0); bw.Write((uint)0);
        WriteSubHdrMP("POEA", 0);
        WriteSubHdrMP("INAM", 4); bw.Write((uint)0);
        WriteSubHdrMP("PDTO", 8); bw.Write((int)0); bw.Write((uint)0);
        WriteSubHdrMP("POCA", 0);
        WriteSubHdrMP("INAM", 4); bw.Write((uint)0);
        WriteSubHdrMP("PDTO", 8); bw.Write((int)0); bw.Write((uint)0);

        var newSubrecords = ms.ToArray();

        int oldSubStart = packPos + 24;
        int oldSubEnd = oldSubStart + (int)oldDataSize;
        int sizeDiff = newSubrecords.Length - (int)oldDataSize;

        var newEsp = new byte[espBytes.Length + sizeDiff];
        Array.Copy(espBytes, 0, newEsp, 0, oldSubStart);
        Array.Copy(newSubrecords, 0, newEsp, oldSubStart, newSubrecords.Length);
        Array.Copy(espBytes, oldSubEnd, newEsp, oldSubStart + newSubrecords.Length, espBytes.Length - oldSubEnd);

        var dsBytes = BitConverter.GetBytes((uint)newSubrecords.Length);
        Array.Copy(dsBytes, 0, newEsp, packPos + 4, 4);

        File.WriteAllBytes(outputPath, newEsp);
        Console.WriteLine($"  PACK MOUNTED PLAYER dataSize: {oldDataSize} -> {newSubrecords.Length}");
    }
}

// ============================================================
// POST-PATCH 2c4: Rebuild PACK MOUNTED HORSE (FormID 0x815)
// Same as PACK 0x812 (HorseTravelPackage) but:
//  - QNAM = 0x01000813 (mounted quest)
//  - Location alias = 0 (MountedDstMarker)
// ============================================================
Console.WriteLine("\nReconstruction du PACK Travel MOUNTED HORSE...");
{
    var espBytes = File.ReadAllBytes(outputPath);

    int packPos = -1;
    for (int i = 0; i < espBytes.Length - 16; i++) {
        if (espBytes[i] == (byte)'P' && espBytes[i+1] == (byte)'A' &&
            espBytes[i+2] == (byte)'C' && espBytes[i+3] == (byte)'K') {
            if (i >= 8 && espBytes[i-8] == (byte)'G' && espBytes[i-7] == (byte)'R' &&
                espBytes[i-6] == (byte)'U' && espBytes[i-5] == (byte)'P') continue;
            uint fid = BitConverter.ToUInt32(espBytes, i + 12);
            if (fid == 0x01000815) { packPos = i; break; }
        }
    }

    if (packPos < 0) {
        Console.WriteLine("  ERREUR: PACK MOUNTED HORSE non trouve");
    } else {
        uint oldDataSize = BitConverter.ToUInt32(espBytes, packPos + 4);

        using var ms = new MemoryStream();
        var bw = new BinaryWriter(ms);

        void WriteStrSubMH(string sig, string value) {
            bw.Write(System.Text.Encoding.ASCII.GetBytes(sig));
            var valBytes = System.Text.Encoding.UTF8.GetBytes(value);
            bw.Write((UInt16)valBytes.Length);
            bw.Write(valBytes);
        }
        void WriteSubHdrMH(string sig, ushort size) {
            bw.Write(System.Text.Encoding.ASCII.GetBytes(sig));
            bw.Write(size);
        }

        WriteStrSubMH("EDID", "SkyrimTTS_MountedTravelPackageHorse\0");

        WriteSubHdrMH("PKDT", 12);
        bw.Write((uint)0x00042000);
        bw.Write((byte)18); bw.Write((byte)0); bw.Write((byte)2); bw.Write((byte)0);
        bw.Write((ushort)0xFFFF); bw.Write((ushort)0);

        WriteSubHdrMH("PSDT", 12);
        bw.Write((sbyte)-1); bw.Write((sbyte)-1); bw.Write((byte)0);
        bw.Write((sbyte)-1); bw.Write((sbyte)-1); bw.Write(new byte[3]); bw.Write((int)0);

        // No CTDA conditions for the horse package (horses with rider have
        // ambiguous sit state)

        WriteSubHdrMH("QNAM", 4);
        bw.Write((uint)0x01000813);  // Mounted quest

        WriteSubHdrMH("PKCU", 12);
        bw.Write((uint)3);
        bw.Write((uint)0x00016FAA);
        bw.Write((uint)3);

        // Input 0: Location = MountedDstMarker (alias 0)
        WriteStrSubMH("ANAM", "Location\0");
        WriteSubHdrMH("PLDT", 12);
        bw.Write((int)8); bw.Write((int)0); bw.Write((int)0);

        // Input 1: Bool (Ride Horse if possible = FALSE - horse can't ride a horse)
        WriteStrSubMH("ANAM", "Bool\0");
        WriteSubHdrMH("CNAM", 1);
        bw.Write((byte)0);

        // Input 2: Bool (Prefer Preferred Path = false)
        WriteStrSubMH("ANAM", "Bool\0");
        WriteSubHdrMH("CNAM", 1);
        bw.Write((byte)0);

        WriteSubHdrMH("UNAM", 1); bw.Write((byte)0);
        WriteSubHdrMH("UNAM", 1); bw.Write((byte)2);
        WriteSubHdrMH("UNAM", 1); bw.Write((byte)4);

        WriteSubHdrMH("XNAM", 1); bw.Write((byte)5);

        WriteSubHdrMH("POBA", 0);
        WriteSubHdrMH("INAM", 4); bw.Write((uint)0);
        WriteSubHdrMH("PDTO", 8); bw.Write((int)0); bw.Write((uint)0);
        WriteSubHdrMH("POEA", 0);
        WriteSubHdrMH("INAM", 4); bw.Write((uint)0);
        WriteSubHdrMH("PDTO", 8); bw.Write((int)0); bw.Write((uint)0);
        WriteSubHdrMH("POCA", 0);
        WriteSubHdrMH("INAM", 4); bw.Write((uint)0);
        WriteSubHdrMH("PDTO", 8); bw.Write((int)0); bw.Write((uint)0);

        var newSubrecords = ms.ToArray();

        int oldSubStart = packPos + 24;
        int oldSubEnd = oldSubStart + (int)oldDataSize;
        int sizeDiff = newSubrecords.Length - (int)oldDataSize;

        var newEsp = new byte[espBytes.Length + sizeDiff];
        Array.Copy(espBytes, 0, newEsp, 0, oldSubStart);
        Array.Copy(newSubrecords, 0, newEsp, oldSubStart, newSubrecords.Length);
        Array.Copy(espBytes, oldSubEnd, newEsp, oldSubStart + newSubrecords.Length, espBytes.Length - oldSubEnd);

        var dsBytes = BitConverter.GetBytes((uint)newSubrecords.Length);
        Array.Copy(dsBytes, 0, newEsp, packPos + 4, 4);

        File.WriteAllBytes(outputPath, newEsp);
        Console.WriteLine($"  PACK MOUNTED HORSE dataSize: {oldDataSize} -> {newSubrecords.Length}");
    }
}

// ============================================================
// POST-PATCH 2d: Rebuild SCEN completely (like we did for PACK)
// Fixes: missing NEXT/HNAM phase markers, action PNAM, ANAM end marker
// Matches exact structure from SCEN.json fixture
// ============================================================
Console.WriteLine("\nReconstruction complete du SCEN...");
{
    var espBytes = File.ReadAllBytes(outputPath);

    // Find SCEN record (FormID 0x01000802)
    int scenPos = -1;
    for (int i = 0; i < espBytes.Length - 16; i++) {
        if (espBytes[i] == (byte)'S' && espBytes[i+1] == (byte)'C' &&
            espBytes[i+2] == (byte)'E' && espBytes[i+3] == (byte)'N') {
            if (i >= 8 && espBytes[i-8] == (byte)'G' && espBytes[i-7] == (byte)'R' &&
                espBytes[i-6] == (byte)'U' && espBytes[i-5] == (byte)'P') continue;
            uint fid = BitConverter.ToUInt32(espBytes, i + 12);
            if (fid == 0x01000802) { scenPos = i; break; }
        }
    }

    if (scenPos < 0) {
        Console.WriteLine("  ERREUR: SCEN record non trouve");
    } else {
        uint oldDataSize = BitConverter.ToUInt32(espBytes, scenPos + 4);
        Console.WriteLine($"  SCEN trouve a offset {scenPos}, dataSize={oldDataSize}");

        using var ms = new MemoryStream();
        var bw = new BinaryWriter(ms);

        void WriteSubHdr2(string sig, ushort size) {
            bw.Write(System.Text.Encoding.ASCII.GetBytes(sig));
            bw.Write(size);
        }
        void WriteStrSub2(string sig, string value) {
            bw.Write(System.Text.Encoding.ASCII.GetBytes(sig));
            var valBytes = System.Text.Encoding.UTF8.GetBytes(value);
            bw.Write((UInt16)valBytes.Length);
            bw.Write(valBytes);
        }

        // 1. EDID
        WriteStrSub2("EDID", "SkyrimTTS_WalkScene\0");

        // 2. FNAM - Scene Flags: NO auto-start flags
        // "Begin on Quest Start" (0x01) prevents manual restart after Stop()
        // We start the scene manually from script, so use 0x00
        WriteSubHdr2("FNAM", 4);
        bw.Write((uint)0x00);

        // 3. PHASE 0 (matching fixture structure exactly)
        WriteSubHdr2("HNAM", 0);  // Phase Start marker
        WriteSubHdr2("NAM0", 1);  // Phase Name (empty string, 1 byte)
        bw.Write((byte)0);
        WriteSubHdr2("NEXT", 0);  // Marker 1 (after start conditions)
        WriteSubHdr2("NEXT", 0);  // Marker 2 (after completion conditions)
        WriteSubHdr2("WNAM", 4);  // Editor Width
        bw.Write((uint)200);
        WriteSubHdr2("HNAM", 0);  // Phase End marker

        // 4. ACTOR 0 = Traveler (alias 1)
        WriteSubHdr2("ALID", 4);
        bw.Write((uint)1);       // Alias ID = 1 (Traveler)
        WriteSubHdr2("LNAM", 4);
        bw.Write((uint)1);       // Flags = 1 (matching real Package scenes)
        WriteSubHdr2("DNAM", 4);
        bw.Write((uint)2);       // Behaviour Flags = 2 (matching real Package scenes)

        // 5. ACTION 1 = Package type, runs TravelPackage on Traveler
        // NOTE: Action indices are 1-based in Skyrim (0 = invalid/no action)
        WriteSubHdr2("ANAM", 2); // Action Type
        bw.Write((ushort)1);     // 1 = Package
        WriteSubHdr2("NAM0", 1); // Name (empty)
        bw.Write((byte)0);
        WriteSubHdr2("ALID", 4); // Actor ID
        bw.Write((int)1);        // Alias 1 = Traveler
        WriteSubHdr2("INAM", 4); // Index
        bw.Write((uint)1);       // Action index 1 (1-based!)
        WriteSubHdr2("SNAM", 4); // Start Phase
        bw.Write((uint)0);       // Phase 0
        WriteSubHdr2("ENAM", 4); // End Phase
        bw.Write((uint)0);       // Phase 0

        // Packages array: one entry = our TravelPackage
        WriteSubHdr2("PNAM", 4);
        bw.Write((uint)0x01000801);  // TravelPackage FormID

        // ANAM End Marker (CRITICAL - tells parser the action is done)
        WriteSubHdr2("ANAM", 0);

        // 6. PNAM - Quest parent
        WriteSubHdr2("PNAM", 4);
        bw.Write((uint)0x01000800);  // Our quest FormID

        // 7. INAM - Last Action Index
        WriteSubHdr2("INAM", 4);
        bw.Write((uint)1);  // Next available action index

        // 8. VNAM - Unknown (16 bytes, all 3s like fixture)
        WriteSubHdr2("VNAM", 16);
        bw.Write((uint)3); bw.Write((uint)3); bw.Write((uint)3); bw.Write((uint)3);

        var newSubrecords = ms.ToArray();
        Console.WriteLine($"  Nouveaux subrecords: {newSubrecords.Length} octets");

        // Replace old subrecords
        int oldSubStart = scenPos + 24;
        int oldSubEnd = oldSubStart + (int)oldDataSize;
        int sizeDiff = newSubrecords.Length - (int)oldDataSize;

        var newEsp = new byte[espBytes.Length + sizeDiff];
        Array.Copy(espBytes, 0, newEsp, 0, oldSubStart);
        Array.Copy(newSubrecords, 0, newEsp, oldSubStart, newSubrecords.Length);
        Array.Copy(espBytes, oldSubEnd, newEsp, oldSubStart + newSubrecords.Length, espBytes.Length - oldSubEnd);

        // Update record dataSize
        var dsBytes = BitConverter.GetBytes((uint)newSubrecords.Length);
        Array.Copy(dsBytes, 0, newEsp, scenPos + 4, 4);

        File.WriteAllBytes(outputPath, newEsp);
        Console.WriteLine($"  SCEN dataSize: {oldDataSize} -> {newSubrecords.Length}");
        Console.WriteLine($"  ESP apres SCEN rebuild: {newEsp.Length} octets");
    }
}

// ============================================================
// POST-PATCH 3: Fix ALL GRUP sizes (esper bug: missing 24-byte header)
// ============================================================
Console.WriteLine("\nCorrection des tailles GRUP...");
{
    var espBytes = File.ReadAllBytes(outputPath);

    // Skip TES4 record first
    uint tes4DataSize = BitConverter.ToUInt32(espBytes, 4);
    int pos = 24 + (int)tes4DataSize;

    int fixCount = 0;
    while (pos < espBytes.Length - 24) {
        // Each top-level element after TES4 should be a GRUP
        if (espBytes[pos] == (byte)'G' && espBytes[pos+1] == (byte)'R' &&
            espBytes[pos+2] == (byte)'U' && espBytes[pos+3] == (byte)'P') {

            uint grupSize = BitConverter.ToUInt32(espBytes, pos + 4);
            string label = System.Text.Encoding.ASCII.GetString(espBytes, pos + 8, 4);

            // Walk ALL records inside the GRUP to compute correct total size
            int contentPos = pos + 24;  // after GRUP header
            uint contentTotal = 0;
            while (contentPos < espBytes.Length - 24) {
                // Check if this looks like a record (not another GRUP)
                string sig = System.Text.Encoding.ASCII.GetString(espBytes, contentPos, 4);
                if (sig == "GRUP") break;  // hit next GRUP or nested GRUP
                uint recDataSize = BitConverter.ToUInt32(espBytes, contentPos + 4);
                uint recTotal = 24 + recDataSize;
                contentTotal += recTotal;
                contentPos += (int)recTotal;
            }
            uint correctGrupSize = 24 + contentTotal;  // GRUP header + all records

            if (grupSize != correctGrupSize) {
                var sizeBytes = BitConverter.GetBytes(correctGrupSize);
                Array.Copy(sizeBytes, 0, espBytes, pos + 4, 4);
                Console.WriteLine($"  GRUP {label}: {grupSize} -> {correctGrupSize} (fix)");
                fixCount++;
            }

            // Advance past this GRUP using correct size
            pos += (int)correctGrupSize;
        } else {
            Console.WriteLine($"  WARN: Expected GRUP at offset {pos}, found '{System.Text.Encoding.ASCII.GetString(espBytes, pos, 4)}'");
            break;
        }
    }

    // Also fix record version fields (esper writes 0, SSE needs 44)
    // Walk all GRUPs and all records inside them
    pos = 24 + (int)tes4DataSize;  // Reset to start of GRUPs
    while (pos < espBytes.Length - 24) {
        if (espBytes[pos] == (byte)'G' && espBytes[pos+1] == (byte)'R' &&
            espBytes[pos+2] == (byte)'U' && espBytes[pos+3] == (byte)'P') {
            uint gsz = BitConverter.ToUInt32(espBytes, pos + 4);
            // Walk all records inside this GRUP
            int recPos = pos + 24;
            int grupEnd = pos + (int)gsz;
            while (recPos < grupEnd - 24) {
                string recSig = System.Text.Encoding.ASCII.GetString(espBytes, recPos, 4);
                if (recSig == "GRUP") break;
                uint recDs = BitConverter.ToUInt32(espBytes, recPos + 4);
                ushort recVer = BitConverter.ToUInt16(espBytes, recPos + 20);
                if (recVer != 44) {
                    var verBytes = BitConverter.GetBytes((UInt16)44);
                    Array.Copy(verBytes, 0, espBytes, recPos + 20, 2);
                    Console.WriteLine($"  Record {recSig} version: {recVer} -> 44");
                    fixCount++;
                }
                recPos += 24 + (int)recDs;  // advance to next record
            }
            pos += (int)gsz;
        } else {
            break;
        }
    }

    if (fixCount > 0) {
        File.WriteAllBytes(outputPath, espBytes);
        Console.WriteLine($"  {fixCount} fix(es) appliques");
    } else {
        Console.WriteLine("  Aucune correction necessaire");
    }

    Console.WriteLine($"\nESP apres GRUP fixes: {espBytes.Length} octets");
}

// ============================================================
// POST-PATCH 4: Append SNDR GRUP with 3 Sound Descriptor records
// 0x803 = SkyrimTTS_AimLoop (looping drum for aiming)
// 0x804 = SkyrimTTS_EnemyDeath (wind swoosh for kills)
// 0x805 = SkyrimTTS_DragonHit (arrow shot for dragon hits)
// ============================================================
Console.WriteLine("\nAjout des Sound Descriptors (SNDR)...");
{
    var espBytes = File.ReadAllBytes(outputPath);

    // Helper: build a single SNDR record's subrecords
    byte[] BuildSndrSubrecords(string editorId, string wavPath, byte looping, byte priority) {
        using var ms = new MemoryStream();
        var bw = new BinaryWriter(ms);

        void WriteSubHdr(string sig, ushort size) {
            bw.Write(System.Text.Encoding.ASCII.GetBytes(sig));
            bw.Write(size);
        }

        // EDID
        var edidBytes = System.Text.Encoding.UTF8.GetBytes(editorId + "\0");
        WriteSubHdr("EDID", (ushort)edidBytes.Length);
        bw.Write(edidBytes);

        // CNAM - Unknown (4 bytes, same value as SkyrimAccessibility mod)
        WriteSubHdr("CNAM", 4);
        bw.Write(new byte[] { 0x0A, 0x54, 0xEF, 0x1E });

        // GNAM - Category (0x0007F80B = SFX category, used by SkyrimAccessibility)
        WriteSubHdr("GNAM", 4);
        bw.Write((uint)0x0007F80B);

        // ANAM - Sound File path (inside Sounds array)
        var pathBytes = System.Text.Encoding.UTF8.GetBytes(wavPath + "\0");
        WriteSubHdr("ANAM", (ushort)pathBytes.Length);
        bw.Write(pathBytes);

        // ONAM - Output Model (0x000ABEF3, used by SkyrimAccessibility)
        WriteSubHdr("ONAM", 4);
        bw.Write((uint)0x000ABEF3);

        // LNAM - Values (4 bytes: Unknown, Looping, Unknown, Rumble)
        // Looping: 0=None, 8=Loop, 16=EnvelopeFast, 32=EnvelopeSlow
        WriteSubHdr("LNAM", 4);
        bw.Write((byte)0);        // Unknown
        bw.Write((byte)looping);  // Looping flag
        bw.Write((byte)0);        // Unknown
        bw.Write((byte)0);        // Rumble

        // BNAM - Values (6 bytes: FreqShift, FreqVariance, Priority, dbVariance, StaticAttenuation)
        WriteSubHdr("BNAM", 6);
        bw.Write((sbyte)0);       // % Frequency Shift
        bw.Write((sbyte)0);       // % Frequency Variance
        bw.Write((byte)priority); // Priority (higher = more important)
        bw.Write((byte)0);        // db Variance
        bw.Write((ushort)0);      // Static Attenuation (x100, 0 = full volume)

        return ms.ToArray();
    }

    // Build the 7 SNDR records (3 originaux + 4 navigation quete)
    var sndr1Sub = BuildSndrSubrecords(
        "SkyrimTTS_AimLoop",
        @"Data\Sound\fx\SkyrimTTS\aim_loop.wav",
        8,    // Looping = Loop
        128   // High priority (aim feedback is critical)
    );
    var sndr2Sub = BuildSndrSubrecords(
        "SkyrimTTS_EnemyDeath",
        @"Data\Sound\fx\SkyrimTTS\enemy_death.wav",
        0,    // No looping
        96    // Medium-high priority
    );
    var sndr3Sub = BuildSndrSubrecords(
        "SkyrimTTS_DragonHit",
        @"Data\Sound\fx\SkyrimTTS\dragon_hit.wav",
        0,    // No looping
        96    // Medium-high priority
    );
    // --- Sons de navigation quete (inspires de LethalAccess) ---
    var sndr4Sub = BuildSndrSubrecords(
        "SkyrimTTS_NavOnTarget",
        @"Data\Sound\fx\SkyrimTTS\On Target.wav",
        0,    // No looping
        100
    );
    var sndr5Sub = BuildSndrSubrecords(
        "SkyrimTTS_NavAlmostOnTarget",
        @"Data\Sound\fx\SkyrimTTS\Almost On Target.wav",
        0,
        100
    );
    var sndr6Sub = BuildSndrSubrecords(
        "SkyrimTTS_NavOffTarget",
        @"Data\Sound\fx\SkyrimTTS\Off Target.wav",
        0,
        100
    );
    var sndr7Sub = BuildSndrSubrecords(
        "SkyrimTTS_NavReached",
        @"Data\Sound\fx\SkyrimTTS\ReachedPosition.wav",
        0,
        100
    );

    // Build record headers (24 bytes each)
    byte[] BuildRecordHeader(byte[] subrecords, uint formId) {
        using var ms = new MemoryStream();
        var bw = new BinaryWriter(ms);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("SNDR"));
        bw.Write((uint)subrecords.Length);  // dataSize
        bw.Write((uint)0);                  // flags
        bw.Write((uint)formId);             // formId
        bw.Write((uint)0);                  // timestamp
        bw.Write((ushort)44);               // version (SSE = 44)
        bw.Write((ushort)0);                // unknown
        bw.Write(subrecords);
        return ms.ToArray();
    }

    var rec1 = BuildRecordHeader(sndr1Sub, 0x01000803);
    var rec2 = BuildRecordHeader(sndr2Sub, 0x01000804);
    var rec3 = BuildRecordHeader(sndr3Sub, 0x01000805);
    var rec4 = BuildRecordHeader(sndr4Sub, 0x0100080A);
    var rec5 = BuildRecordHeader(sndr5Sub, 0x0100080B);
    var rec6 = BuildRecordHeader(sndr6Sub, 0x0100080C);
    var rec7 = BuildRecordHeader(sndr7Sub, 0x0100080D);

    // Build GRUP header
    uint grupContentSize = (uint)(rec1.Length + rec2.Length + rec3.Length +
                                  rec4.Length + rec5.Length + rec6.Length + rec7.Length);
    uint grupTotalSize = 24 + grupContentSize;  // GRUP header (24) + records

    using var grupMs = new MemoryStream();
    var gw = new BinaryWriter(grupMs);
    gw.Write(System.Text.Encoding.ASCII.GetBytes("GRUP"));
    gw.Write(grupTotalSize);
    gw.Write(System.Text.Encoding.ASCII.GetBytes("SNDR"));  // label
    gw.Write((uint)0);   // type = 0 (top-level)
    gw.Write((uint)0);   // stamp
    gw.Write((uint)0);   // unknown
    gw.Write(rec1);
    gw.Write(rec2);
    gw.Write(rec3);
    gw.Write(rec4);
    gw.Write(rec5);
    gw.Write(rec6);
    gw.Write(rec7);

    var sndrGrup = grupMs.ToArray();

    // Append SNDR GRUP to ESP
    var newEsp = new byte[espBytes.Length + sndrGrup.Length];
    Array.Copy(espBytes, 0, newEsp, 0, espBytes.Length);
    Array.Copy(sndrGrup, 0, newEsp, espBytes.Length, sndrGrup.Length);

    File.WriteAllBytes(outputPath, newEsp);

    Console.WriteLine($"  SNDR GRUP: {sndrGrup.Length} octets");
    Console.WriteLine($"  SkyrimTTS_AimLoop          (0x803) - boucle pour visee");
    Console.WriteLine($"  SkyrimTTS_EnemyDeath       (0x804) - mort ennemi");
    Console.WriteLine($"  SkyrimTTS_DragonHit        (0x805) - touche dragon");
    Console.WriteLine($"  SkyrimTTS_NavOnTarget      (0x80A) - cible devant");
    Console.WriteLine($"  SkyrimTTS_NavAlmostOnTarget(0x80B) - cible cote");
    Console.WriteLine($"  SkyrimTTS_NavOffTarget     (0x80C) - cible derriere");
    Console.WriteLine($"  SkyrimTTS_NavReached       (0x80D) - destination atteinte");
    Console.WriteLine($"  ESP apres SNDR: {newEsp.Length} octets");
}

// ============================================================
// POST-PATCH 5: Append SOUN GRUP with 3 Sound Marker records
// Papyrus type "Sound" = SOUN records (NOT SNDR)
// Each SOUN has SDSC pointing to its SNDR descriptor
// 0x806 = SkyrimTTS_SMAimLoop    -> SNDR 0x803
// 0x807 = SkyrimTTS_SMEnemyDeath -> SNDR 0x804
// 0x808 = SkyrimTTS_SMDragonHit  -> SNDR 0x805
// ============================================================
Console.WriteLine("\nAjout des Sound Markers (SOUN)...");
{
    var espBytes = File.ReadAllBytes(outputPath);

    // Helper: build a SOUN record (EDID + OBND + SDSC)
    byte[] BuildSounRecord(string editorId, uint sndrFormId, uint sounFormId) {
        using var ms = new MemoryStream();
        var bw = new BinaryWriter(ms);

        // -- Subrecords --
        // EDID
        var edidBytes = System.Text.Encoding.UTF8.GetBytes(editorId + "\0");
        bw.Write(System.Text.Encoding.ASCII.GetBytes("EDID"));
        bw.Write((ushort)edidBytes.Length);
        bw.Write(edidBytes);

        // OBND - Object Bounds (12 bytes of zeros, required)
        bw.Write(System.Text.Encoding.ASCII.GetBytes("OBND"));
        bw.Write((ushort)12);
        bw.Write(new byte[12]);

        // SDSC - Sound Descriptor reference (FormID of our SNDR)
        bw.Write(System.Text.Encoding.ASCII.GetBytes("SDSC"));
        bw.Write((ushort)4);
        bw.Write(sndrFormId);

        var subrecords = ms.ToArray();

        // -- Record header --
        using var recMs = new MemoryStream();
        var rw = new BinaryWriter(recMs);
        rw.Write(System.Text.Encoding.ASCII.GetBytes("SOUN"));
        rw.Write((uint)subrecords.Length);  // dataSize
        rw.Write((uint)0);                  // flags
        rw.Write(sounFormId);               // formId
        rw.Write((uint)0);                  // timestamp
        rw.Write((ushort)44);               // version (SSE)
        rw.Write((ushort)0);                // unknown
        rw.Write(subrecords);
        return recMs.ToArray();
    }

    var soun1 = BuildSounRecord("SkyrimTTS_SMAimLoop",         0x01000803, 0x01000806);
    var soun2 = BuildSounRecord("SkyrimTTS_SMEnemyDeath",      0x01000804, 0x01000807);
    var soun3 = BuildSounRecord("SkyrimTTS_SMDragonHit",       0x01000805, 0x01000808);
    var soun4 = BuildSounRecord("SkyrimTTS_SMNavOnTarget",     0x0100080A, 0x0100080E);
    var soun5 = BuildSounRecord("SkyrimTTS_SMNavAlmostTarget", 0x0100080B, 0x0100080F);
    var soun6 = BuildSounRecord("SkyrimTTS_SMNavOffTarget",    0x0100080C, 0x01000810);
    var soun7 = BuildSounRecord("SkyrimTTS_SMNavReached",      0x0100080D, 0x01000811);

    // Build SOUN GRUP
    uint grupContentSize = (uint)(soun1.Length + soun2.Length + soun3.Length +
                                  soun4.Length + soun5.Length + soun6.Length + soun7.Length);
    uint grupTotalSize = 24 + grupContentSize;

    using var grupMs = new MemoryStream();
    var gw = new BinaryWriter(grupMs);
    gw.Write(System.Text.Encoding.ASCII.GetBytes("GRUP"));
    gw.Write(grupTotalSize);
    gw.Write(System.Text.Encoding.ASCII.GetBytes("SOUN"));
    gw.Write((uint)0);   // type = 0 (top-level)
    gw.Write((uint)0);   // stamp
    gw.Write((uint)0);   // unknown
    gw.Write(soun1);
    gw.Write(soun2);
    gw.Write(soun3);
    gw.Write(soun4);
    gw.Write(soun5);
    gw.Write(soun6);
    gw.Write(soun7);

    var sounGrup = grupMs.ToArray();

    // Append SOUN GRUP to ESP
    var newEsp = new byte[espBytes.Length + sounGrup.Length];
    Array.Copy(espBytes, 0, newEsp, 0, espBytes.Length);
    Array.Copy(sounGrup, 0, newEsp, espBytes.Length, sounGrup.Length);

    File.WriteAllBytes(outputPath, newEsp);

    Console.WriteLine($"  SOUN GRUP: {sounGrup.Length} octets");
    Console.WriteLine($"  SkyrimTTS_SMAimLoop          (0x806) -> SNDR 0x803");
    Console.WriteLine($"  SkyrimTTS_SMEnemyDeath       (0x807) -> SNDR 0x804");
    Console.WriteLine($"  SkyrimTTS_SMDragonHit        (0x808) -> SNDR 0x805");
    Console.WriteLine($"  SkyrimTTS_SMNavOnTarget      (0x80E) -> SNDR 0x80A");
    Console.WriteLine($"  SkyrimTTS_SMNavAlmostTarget  (0x80F) -> SNDR 0x80B");
    Console.WriteLine($"  SkyrimTTS_SMNavOffTarget     (0x810) -> SNDR 0x80C");
    Console.WriteLine($"  SkyrimTTS_SMNavReached       (0x811) -> SNDR 0x80D");
    Console.WriteLine($"\nESP apres SOUN: {newEsp.Length} octets");
}

// ============================================================
// POST-PATCH 6: Append CELL override for Ustengrav gates
// Overrides 3 gate REFR records with "Initially Disabled" flag
// so blind players can pass without the Whirlwind Sprint puzzle.
// Gate FormIDs (from Skyrim.esm): 0x0002656B, 0x0003B2E5, 0x0003B2E7
// Base object: 0x0003B2E1 (dungeon gate activator in Ustengrav02)
//
// CELL record copied from "Ustengrav gate removal" mod (compressed,
// preserves all original subrecords: lighting, water, location, etc.)
// Block=8, Sub-Block=9 (matching Skyrim.esm interior cell organization)
// ============================================================
Console.WriteLine("\nAjout des overrides grilles Ustengrav (Initially Disabled)...");
{
    var espBytes = File.ReadAllBytes(outputPath);

    // --- CELL record: copied from mod ESP (208 bytes, compressed) ---
    // This is the full Ustengrav02 CELL override with all subrecords intact
    // (EDID, FULL, DATA, XCLL, LTMP, XCLW, XLCN, XCIM)
    // Flag 0x00040000 = compressed, decompressed size = 227 bytes
    var cellRecord = new byte[] {
        0x43, 0x45, 0x4C, 0x4C, 0xB8, 0x00, 0x00, 0x00, // CELL, dataSize=184
        0x00, 0x00, 0x04, 0x00,                             // flags=0x00040000 (compressed)
        0xAA, 0x52, 0x01, 0x00,                             // formId=0x000152AA
        0x00, 0x00, 0x00, 0x00,                             // timestamp=0
        0x2C, 0x00, 0x07, 0x00,                             // version=44 (SSE), unknown=7
        // Compressed data (184 bytes: 4 bytes decomp size + 180 bytes zlib)
        0xE3, 0x00, 0x00, 0x00, // decompressed size = 227
        0x78, 0xDA, 0x73, 0x75, 0xF1, 0x74, 0xE1, 0x61,
        0x08, 0x2D, 0x2E, 0x49, 0xCD, 0x4B, 0x2F, 0x4A,
        0x2C, 0x33, 0x30, 0x62, 0x70, 0x0B, 0xF5, 0xF1,
        0x11, 0x44, 0x88, 0x28, 0xB8, 0xA4, 0x16, 0x94,
        0x64, 0x14, 0x33, 0xB8, 0x38, 0x86, 0x38, 0x32,
        0x31, 0x34, 0x33, 0x44, 0x38, 0xFB, 0xF8, 0xC4,
        0x30, 0x18, 0x19, 0x19, 0x31, 0x80, 0x80, 0x7E,
        0x74, 0x06, 0x90, 0x5C, 0xE5, 0xCC, 0x70, 0x20,
        0xCA, 0x8D, 0x01, 0x0E, 0x1A, 0xEC, 0x61, 0xB4,
        0x95, 0x81, 0x22, 0x83, 0xBE, 0x81, 0x1C, 0x83,
        0xA9, 0x91, 0x02, 0x83, 0xA9, 0xAE, 0x02, 0x83,
        0xA4, 0x18, 0x1F, 0x43, 0x80, 0xA7, 0x21, 0x54,
        0x5F, 0x83, 0x3D, 0x8C, 0x86, 0xE9, 0xFC, 0xCF,
        0xCE, 0xC0, 0xE0, 0x13, 0xE2, 0x1B, 0xC0, 0xC2,
        0xF0, 0x26, 0x91, 0x19, 0x64, 0x57, 0x38, 0x0B,
        0x58, 0x3C, 0xC2, 0xC7, 0xD9, 0x8F, 0x85, 0x61,
        0xFF, 0x24, 0x46, 0xA0, 0x98, 0xA7, 0x2F, 0x0B,
        0x43, 0xBB, 0x1A, 0x17, 0x43, 0x84, 0x6B, 0x14,
        0x50, 0xAC, 0xF9, 0x0D, 0x48, 0x9D, 0xAF, 0x3F,
        0x0B, 0xC3, 0xA1, 0x2B, 0x4C, 0x40, 0x96, 0x33,
        0x50, 0x36, 0x34, 0x82, 0x07, 0xC8, 0x72, 0x0C,
        0x66, 0x61, 0xF0, 0x5D, 0xC5, 0xC8, 0x00, 0x00,
        0xB5, 0xC7, 0x2E, 0xBB
    };

    // --- Build 3 REFR records for the gates (Initially Disabled) ---
    // flags = 0x00000C20: Persistent(0x400) + Initially Disabled(0x800) + bit5(0x20)
    // Original gates had flags 0x420 (Persistent + bit5), we add 0x800
    byte[] BuildGateRefr(uint formId) {
        using var ms = new MemoryStream();
        var bw = new BinaryWriter(ms);

        // NAME subrecord: base object = 0x0003B2E1 (gate activator)
        bw.Write(System.Text.Encoding.ASCII.GetBytes("NAME"));
        bw.Write((ushort)4);
        bw.Write((uint)0x0003B2E1);

        var subrecords = ms.ToArray();

        using var recMs = new MemoryStream();
        var rw = new BinaryWriter(recMs);
        rw.Write(System.Text.Encoding.ASCII.GetBytes("REFR"));
        rw.Write((uint)subrecords.Length);   // dataSize = 10
        rw.Write((uint)0x00000C20);          // flags: Persistent + Initially Disabled + bit5
        rw.Write(formId);                     // formId (from Skyrim.esm)
        rw.Write((uint)0);                    // timestamp
        rw.Write((ushort)44);                 // version (SSE)
        rw.Write((ushort)0);                  // unknown
        rw.Write(subrecords);
        return recMs.ToArray();
    }

    var gate1 = BuildGateRefr(0x0002656B);
    var gate2 = BuildGateRefr(0x0003B2E5);
    var gate3 = BuildGateRefr(0x0003B2E7);

    // --- Persistent Children GRUP (type 8) ---
    uint persistGroupContent = (uint)(gate1.Length + gate2.Length + gate3.Length);
    uint persistGroupSize = 24 + persistGroupContent;

    using var persistMs = new MemoryStream();
    var pw = new BinaryWriter(persistMs);
    pw.Write(System.Text.Encoding.ASCII.GetBytes("GRUP"));
    pw.Write(persistGroupSize);
    pw.Write((uint)0x000152AA);   // label = parent CELL FormID
    pw.Write((uint)8);            // type = 8 (Cell Persistent Children)
    pw.Write((uint)0);            // stamp
    pw.Write((uint)0);            // unknown
    pw.Write(gate1);
    pw.Write(gate2);
    pw.Write(gate3);
    var persistGroup = persistMs.ToArray();

    // --- Cell Children GRUP (type 6) ---
    uint cellChildrenSize = 24 + (uint)persistGroup.Length;

    using var childMs = new MemoryStream();
    var chw = new BinaryWriter(childMs);
    chw.Write(System.Text.Encoding.ASCII.GetBytes("GRUP"));
    chw.Write(cellChildrenSize);
    chw.Write((uint)0x000152AA);  // label = parent CELL FormID
    chw.Write((uint)6);           // type = 6 (Cell Children)
    chw.Write((uint)0);           // stamp
    chw.Write((uint)0);           // unknown
    chw.Write(persistGroup);
    var cellChildrenGroup = childMs.ToArray();

    // --- Cell Sub-Block GRUP (type 3) ---
    // label = 9 (matching Skyrim.esm sub-block number for Ustengrav02)
    uint subBlockSize = 24 + (uint)cellRecord.Length + (uint)cellChildrenGroup.Length;

    using var subBlockMs = new MemoryStream();
    var sbw = new BinaryWriter(subBlockMs);
    sbw.Write(System.Text.Encoding.ASCII.GetBytes("GRUP"));
    sbw.Write(subBlockSize);
    sbw.Write((uint)9);           // label = sub-block number 9 (from Skyrim.esm)
    sbw.Write((uint)3);           // type = 3 (Interior Cell Sub-Block)
    sbw.Write((uint)0);           // stamp
    sbw.Write((uint)0);           // unknown
    sbw.Write(cellRecord);        // CELL record (compressed, from mod)
    sbw.Write(cellChildrenGroup);
    var subBlock = subBlockMs.ToArray();

    // --- Cell Block GRUP (type 2) ---
    // label = 8 (matching Skyrim.esm block number for Ustengrav02)
    uint blockSize = 24 + (uint)subBlock.Length;

    using var blockMs = new MemoryStream();
    var bkw = new BinaryWriter(blockMs);
    bkw.Write(System.Text.Encoding.ASCII.GetBytes("GRUP"));
    bkw.Write(blockSize);
    bkw.Write((uint)8);           // label = block number 8 (from Skyrim.esm)
    bkw.Write((uint)2);           // type = 2 (Interior Cell Block)
    bkw.Write((uint)0);           // stamp
    bkw.Write((uint)0);           // unknown
    bkw.Write(subBlock);
    var block = blockMs.ToArray();

    // --- Top-level CELL GRUP (type 0) ---
    uint topGrupSize = 24 + (uint)block.Length;

    using var topMs = new MemoryStream();
    var tw2 = new BinaryWriter(topMs);
    tw2.Write(System.Text.Encoding.ASCII.GetBytes("GRUP"));
    tw2.Write(topGrupSize);
    tw2.Write(System.Text.Encoding.ASCII.GetBytes("CELL"));  // label = "CELL"
    tw2.Write((uint)0);           // type = 0 (top-level)
    tw2.Write((uint)0);           // stamp
    tw2.Write((uint)0);           // unknown
    tw2.Write(block);
    var topGrup = topMs.ToArray();

    // Append to ESP
    var newEsp = new byte[espBytes.Length + topGrup.Length];
    Array.Copy(espBytes, 0, newEsp, 0, espBytes.Length);
    Array.Copy(topGrup, 0, newEsp, espBytes.Length, topGrup.Length);

    File.WriteAllBytes(outputPath, newEsp);

    Console.WriteLine($"  CELL Ustengrav02 override (0x000152AA) - compressed, all subrecords");
    Console.WriteLine($"  Block=8, Sub-Block=9 (matching Skyrim.esm)");
    Console.WriteLine($"  Gate 1: REFR 0x0002656B -> Initially Disabled");
    Console.WriteLine($"  Gate 2: REFR 0x0003B2E5 -> Initially Disabled");
    Console.WriteLine($"  Gate 3: REFR 0x0003B2E7 -> Initially Disabled");
    Console.WriteLine($"  Taille CELL GRUP: {topGrup.Length} octets");
    Console.WriteLine($"\nESP final: {newEsp.Length} octets");
}

