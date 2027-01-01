// Stands in for tools/nsp_extract in desktop/tests/e2e.py: same command line, but the "game" it unpacks is made up here
// (one function: mov w0,#42; ret). Nothing from Nintendo is involved in the test.
using System.Buffers.Binary;

static void U32(byte[] b, int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at), v);

if (args is ["--info", _, var nsp])
{
    Console.WriteLine(Path.GetFileName(nsp).Contains("update") ? "meta 0100965017338800 458752 Patch" : "meta 0100965017338000 0 Application");
    return 0;
}
if (args.Length != 4) return 2;
var exefs = Path.Combine(args[3], "exefs"); var romfs = Path.Combine(args[3], "romfs");
foreach (var d in new[] { "Archive", "movie", "nro", "stream" }) Directory.CreateDirectory(Path.Combine(romfs, d));
foreach (var f in new[] { "boot.nbinit", "ac.nx.archiveconfig" }) File.WriteAllText(Path.Combine(romfs, f), "fixture");
Directory.CreateDirectory(exefs);

// NSO0, uncompressed: text at 0, rodata at 0x1000, data at 0x2000
const int header = 0x100, seg = 0x1000;
var nso = new byte[header + 3 * seg];
"NSO0"u8.CopyTo(nso);
for (var i = 0; i < 3; i++)
{
    U32(nso, 0x10 + i * 0x10, (uint)(header + i * seg)); U32(nso, 0x14 + i * 0x10, (uint)(i * seg)); U32(nso, 0x18 + i * 0x10, seg);
    U32(nso, 0x60 + i * 4, seg);
}
"made-up game"u8.CopyTo(nso.AsSpan(0x40));
for (var at = header; at < header + seg; at += 4) U32(nso, at, 0xD503201F);   // nop
U32(nso, header, 0x14000002);        // b +8, over the MOD0 offset word
U32(nso, header + 4, 0);
U32(nso, header + 8, 0x52800540);    // mov w0, #42
U32(nso, header + 12, 0xD65F03C0);   // ret
File.WriteAllBytes(Path.Combine(exefs, "main"), nso);
Console.WriteLine("done");
return 0;
