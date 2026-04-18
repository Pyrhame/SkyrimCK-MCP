using esper;
using esper.setup;
using esper.resolution;
using esper.elements;
using esper.data;
using esper.plugins;

// Search Skyrim.esm for Ustengrav-related records
Console.WriteLine("=== Searching Skyrim.esm for Ustengrav records ===");

var session = new Session(Games.SSE, new SessionOptions());

// Load Skyrim.esm directly from Steam
var esmPath = @"C:\Program Files (x86)\Steam\steamapps\common\Skyrim Special Edition\Data\Skyrim.esm";
Console.WriteLine($"Loading {esmPath}...");
var plugin = session.pluginManager.LoadPlugin(esmPath);
Console.WriteLine($"Loaded! {plugin.records.Count} records.");

// Search for records with "Ustengrav" or "portcullis" in editor ID
Console.WriteLine("\n=== Records with 'Ustengrav' in EditorID ===");
int count = 0;
foreach (var rec in plugin.records) {
    try {
        var edid = rec.editorId;
        if (edid != null && edid.IndexOf("Ustengrav", StringComparison.OrdinalIgnoreCase) >= 0) {
            var sig = rec.header.signature.ToString();
            Console.WriteLine($"  {sig} 0x{rec.fileFormId:X8} : {edid}");
            count++;
        }
    } catch { }
}
Console.WriteLine($"Found {count} records with Ustengrav in EditorID.");

// Search for records with "portcullis" or "Portcullis" in editor ID
Console.WriteLine("\n=== Records with 'Portcullis' in EditorID ===");
count = 0;
foreach (var rec in plugin.records) {
    try {
        var edid = rec.editorId;
        if (edid != null && edid.IndexOf("Portcullis", StringComparison.OrdinalIgnoreCase) >= 0) {
            var sig = rec.header.signature.ToString();
            Console.WriteLine($"  {sig} 0x{rec.fileFormId:X8} : {edid}");
            count++;
        }
    } catch { }
}
Console.WriteLine($"Found {count} records with Portcullis in EditorID.");

Console.WriteLine("\nDone!");
