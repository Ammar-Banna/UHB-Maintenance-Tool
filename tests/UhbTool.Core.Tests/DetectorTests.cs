using System.IO.Compression;
using System.Text;
using UhbTool.Core;

public sealed class DetectorTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("uhb-detect").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    /// <summary>Writes the smallest valid .exe with one section, plus attached data.</summary>
    private string Exe(string name, byte[] body, byte[]? attached = null, string section = ".rsrc")
    {
        var size = (body.Length + 511) / 512 * 512;
        var data = new byte[512 + size];
        using (var w = new BinaryWriter(new MemoryStream(data)))
        {
            void At(int offset, Action write) { w.BaseStream.Position = offset; write(); }
            At(0, () => w.Write((ushort)0x5A4D));
            At(0x3C, () => w.Write(0x80));
            At(0x80, () => { w.Write(0x4550); w.Write((ushort)0x14C); w.Write((ushort)1); w.Write(0L); w.Write(0); w.Write((ushort)224); w.Write((ushort)0x102); });
            At(0x98, () => w.Write((ushort)0x10B));
            At(0x98 + 32, () => { w.Write(0x1000); w.Write(0x200); });      // alignments
            At(0x98 + 56, () => { w.Write(0x100000); w.Write(0x200); });    // image and header size
            At(0x98 + 92, () => w.Write(16));                               // data directories
            At(0x98 + 224, () => { w.Write(Encoding.ASCII.GetBytes(section.PadRight(8, '\0'))); w.Write(size); w.Write(0x1000); w.Write(size); w.Write(512); });
            At(512, () => w.Write(body));
        }
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, [.. data, .. attached ?? []]);
        return path;
    }

    private static byte[] A(string s) => Encoding.ASCII.GetBytes(s);
    private static byte[] U(string s) => Encoding.Unicode.GetBytes(s);

    [Theory]
    [InlineData("JR.Inno.Setup", "Inno Setup", "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-")]
    [InlineData("Nullsoft.NSIS.exehead", "NSIS", "/S")]
    [InlineData("SquirrelTemp", "Squirrel", "--silent")]
    [InlineData("Advanced Installer", "Advanced Installer", "/exenoui /qn /norestart")]
    [InlineData("InstallShield (R)", "InstallShield", "/s /v\"/qn /norestart\"")]
    [InlineData("install4j", "install4j", "-q -overwrite")]
    [InlineData("BitRock", "InstallBuilder (BitRock)", "--mode unattended --unattendedmodeui none")]
    [InlineData("wextract.pdb", "IExpress", "/Q")]
    public void Recognises_engines_in_ascii_and_unicode(string marker, string type, string arguments)
    {
        foreach (var body in new[] { A("xx" + marker), U("xx" + marker) })
        {
            var d = InstallerDetector.Detect(Exe("setup.exe", body));
            Assert.Equal((Certainty.Engine, type, arguments), (d.Certainty, d.Type, d.Arguments));
        }
    }

    [Fact]
    public void Recognises_wix_by_section_and_nsis_by_attached_data()
    {
        Assert.Equal("WiX Burn", InstallerDetector.Detect(Exe("a.exe", A("x"), section: ".wixburn")).Type);
        Assert.Equal("NSIS", InstallerDetector.Detect(Exe("b.exe", A("x"), A("\0\0NullsoftInst"))).Type);
    }

    [Fact]
    public void Ignores_other_installers_carried_as_payload()
    {
        var path = Exe("bundle.exe", A("JR.Inno.Setup"), A("NullsoftInst Nullsoft.NSIS.exehead .wixburn"));
        Assert.Equal("Inno Setup", InstallerDetector.Detect(path).Type);
        Assert.Equal(Certainty.Unknown, InstallerDetector.Detect(Exe("c.exe", A("x"), A("JR.Inno.Setup"))).Certainty);
    }

    [Theory]
    [InlineData("python-3.9.7-amd64.exe", "Python")]
    [InlineData("ChromeSetup.exe", "Google Chrome")]
    [InlineData("AcroRdrDC1902120058_en_US.exe", "Adobe Acrobat Reader")]
    [InlineData("VSCodeUserSetup-x64-1.102.0.exe", "Visual Studio Code")]
    [InlineData("vs_community__50541366.1623939085.exe", "Visual Studio")]
    [InlineData("jdk-17_windows-x64_bin.exe", "Java")]
    [InlineData("winrar-x64-571.exe", "WinRAR")]
    [InlineData("SQL2022-SSEI-Expr.exe", "SQL Server Express")]
    public void Known_products_win_over_their_engine(string file, string product)
    {
        var d = InstallerDetector.Detect(Exe(file, A("Nullsoft.NSIS.exehead")));
        Assert.Equal((Certainty.Product, product), (d.Certainty, d.Type));
        Assert.NotEqual("", d.Arguments);
    }

    [Theory]
    [InlineData("OfficeSetupen.exe")]
    [InlineData("Firefox Installer.exe")]
    public void Installers_without_a_silent_mode_need_a_person(string file)
    {
        var d = InstallerDetector.Detect(Exe(file, A("x")));
        Assert.True(d is { Interactive: true, Arguments: "" });
    }

    [Fact]
    public void Reads_the_product_name_even_when_the_file_was_renamed()
    {
        // As in real files: a six byte header, then the key, padded to a multiple of four bytes.
        var d = InstallerDetector.Detect(Exe("setup.exe", U("hdrFileDescription\0\0Google Update Setup\0")));
        Assert.Equal("Google Chrome", d.Type);
        Assert.Null(InstallerDetector.Detect(Exe("w.exe", U("hdrProductName\0\0Microsoft Windows Operating System\0"))).ProductName);
        Assert.Equal("Real", InstallerDetector.Detect(Exe("g.exe", U("hdrProductName\0\0SOFTWARE\\Microsoft1\0hdrProductName\0\0Real\0"))).ProductName);
        Assert.Equal("My App", InstallerDetector.Detect(Exe("s.exe", U("hdrProductName\0\0My App\0"))).ProductName);
    }

    [Fact]
    public void Unreadable_or_plain_programs_are_unknown()
    {
        var text = Path.Combine(_dir, "fake.exe");
        File.WriteAllText(text, "not a program");
        Assert.Equal(Certainty.Unknown, InstallerDetector.Detect(text).Certainty);
        File.WriteAllText(text, "");
        Assert.Equal(Certainty.Unknown, InstallerDetector.Detect(text).Certainty);
        Assert.Equal(Certainty.Unknown, InstallerDetector.Detect(Exe("plain.exe", A("hello"))).Certainty);
    }

    [Theory]
    [InlineData("a.msix", "AppxManifest.xml")]
    [InlineData("a.msixbundle", "AppxMetadata/AppxBundleManifest.xml")]
    public void Reads_the_identity_of_store_packages(string file, string manifest)
    {
        var path = Path.Combine(_dir, file);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        using (var w = new StreamWriter(zip.CreateEntry(manifest).Open())) w.Write("<Package xmlns='urn:x'><Identity Name='Contoso.App' Version='1.0'/></Package>");
        Assert.Equal("appx:Contoso.App", InstallerDetector.Detect(path).Verify);
    }

    [Theory]
    [InlineData("k.msu", "wusa.exe", "\"/a b/k.msu\" /quiet")]
    [InlineData("k.msp", "msiexec.exe", "/p \"/a b/k.msp\" /quiet")]
    [InlineData("k.reg", "reg.exe", "import \"/a b/k.reg\"")]
    [InlineData("k.cmd", "cmd.exe", "/d /c \"\"/a b/k.cmd\" /quiet\"")]
    public void Builds_commands_for_the_new_file_types(string file, string program, string arguments)
    {
        var c = CommandBuilder.Build(new() { Arguments = "/quiet" }, "/a b/" + file);
        Assert.Equal((program, arguments), (c.FileName, c.Arguments));
    }

    [Fact]
    public void Store_package_paths_are_quoted_for_powershell() =>
        Assert.Contains("$p='/it''s/a.msix'", CommandBuilder.Build(new(), "/it's/a.msix").Arguments);
}
