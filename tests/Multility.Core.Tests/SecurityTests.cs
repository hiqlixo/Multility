using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Multility.Core.Security;
using Multility.Core.Text;
using Xunit;

namespace Multility.Core.Tests;

public class SecurityTests
{
    [Fact]
    public void Password_HasEveryClassAndLength()
    {
        for (var i = 0; i < 50; i++)
        {
            var p = PasswordGenerator.Password(new PasswordOptions { Length = 12 });
            Assert.Equal(12, p.Length);
            Assert.Contains(p, char.IsUpper);
            Assert.Contains(p, char.IsLower);
            Assert.Contains(p, char.IsDigit);
            Assert.Contains(p, c => !char.IsLetterOrDigit(c));
            Assert.DoesNotContain(p, c => "Il1O0o".Contains(c));
        }
    }

    [Fact]
    public void Passphrase_UsesWordList()
    {
        Assert.True(PasswordGenerator.Words.Count >= 700);
        var p = PasswordGenerator.Passphrase(new PassphraseOptions { Words = 5, Separator = "-" });
        var parts = p.Split('-');
        Assert.Equal(5, parts.Length);
        Assert.Single(parts, w => w.Any(char.IsDigit));
        Assert.All(parts, w => Assert.True(char.IsUpper(w[0])));
        Assert.InRange(PasswordGenerator.Entropy(new PassphraseOptions { Words = 6 }), 60, 75);
        Assert.Equal("Forte", PasswordGenerator.Strength(PasswordGenerator.Entropy(new PasswordOptions { Length = 16 })));
    }

    [Fact]
    public async Task Hash_KnownValues()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("mlt-hash").FullName, "abc.txt");
        await File.WriteAllTextAsync(path, "abc");
        var h = await FileHasher.ComputeAsync(path);
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", h.Sha256);
        Assert.Equal("900150983cd24fb0d6963f7d28e17f72", h.Md5);
        Assert.Equal("SHA-256", h.Match("SHA256: BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD"));
        Assert.Equal("MD5", h.Match("900150983cd24fb0d6963f7d28e17f72  abc.txt"));
        Assert.Null(h.Match("deadbeef"));
    }

    [Fact]
    public void Strip_Office_RemovesAuthor()
    {
        var dir = Directory.CreateTempSubdirectory("mlt-meta").FullName;
        var input = Path.Combine(dir, "laudo.docx");
        using (var zip = ZipFile.Open(input, ZipArchiveMode.Create))
        {
            var core = zip.CreateEntry("docProps/core.xml");
            using (var w = new StreamWriter(core.Open()))
                w.Write("""<?xml version="1.0"?><cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:creator>Henrique</dc:creator><cp:lastModifiedBy>Henrique</cp:lastModifiedBy></cp:coreProperties>""");
            var app = zip.CreateEntry("docProps/app.xml");
            using (var w = new StreamWriter(app.Open()))
                w.Write("""<?xml version="1.0"?><Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/extended-properties"><Company>Hospital X</Company><Pages>1</Pages></Properties>""");
            var body = zip.CreateEntry("word/document.xml");
            using (var w = new StreamWriter(body.Open())) w.Write("<doc/>");
        }

        var output = Path.Combine(dir, "laudo_sem_metadados.docx");
        MetadataStripper.Strip(input, output);
        using var result = ZipFile.OpenRead(output);
        string Read(string name) { using var r = new StreamReader(result.GetEntry(name)!.Open()); return r.ReadToEnd(); }
        Assert.DoesNotContain("Henrique", Read("docProps/core.xml"));
        Assert.DoesNotContain("Hospital X", Read("docProps/app.xml"));
        Assert.Contains("<Pages>1</Pages>", Read("docProps/app.xml"));
        Assert.Equal("<doc/>", Read("word/document.xml"));
    }

    [Fact]
    public void Strip_Pdf_RemovesInfo()
    {
        var dir = Directory.CreateTempSubdirectory("mlt-meta-pdf").FullName;
        var input = Path.Combine(dir, "a.pdf");
        Pdf.PdfFonts.EnsureConfigured();
        using (var doc = new PdfSharp.Pdf.PdfDocument())
        {
            doc.AddPage();
            doc.Info.Author = "Henrique Autor";
            doc.Info.Title = "Laudo confidencial";
            doc.Save(input);
        }
        var output = Path.Combine(dir, "a_sem.pdf");
        MetadataStripper.Strip(input, output);
        var bytes = File.ReadAllText(output, System.Text.Encoding.Latin1);
        Assert.DoesNotContain("Henrique Autor", bytes);
        Assert.DoesNotContain("Laudo confidencial", bytes);
    }

    [Theory]
    [InlineData("529.982.247-25", true)]
    [InlineData("52998224725", true)]
    [InlineData("529.982.247-24", false)]
    [InlineData("111.111.111-11", false)]
    public void Cpf(string value, bool valid) => Assert.Equal(valid, Anonymizer.IsCpf(value));

    [Fact]
    public void Cnpj_And_Cns()
    {
        Assert.True(Anonymizer.IsCnpj("11.222.333/0001-81"));
        Assert.False(Anonymizer.IsCnpj("11.222.333/0001-82"));
        Assert.True(Anonymizer.IsCns(MakeCns("70000000000000")));
        Assert.False(Anonymizer.IsCns("700000000000001"));
    }

    private static string MakeCns(string first14)
    {
        for (var last = 0; last <= 9; last++)
        {
            var candidate = first14 + last;
            if (Anonymizer.IsCns(candidate)) return candidate;
        }
        // Sem dígito válido com esse prefixo: troca o penúltimo.
        return MakeCns(first14[..13] + ((first14[13] - '0' + 1) % 10));
    }

    [Fact]
    public void Anonymize_MedicalNote()
    {
        var text = "Paciente: Maria da Silva Souza, CPF 529.982.247-25, nascida em 12/03/1985, tel (11) 98765-4321, " +
                   "e-mail maria.souza@gmail.com, CEP 01310-100. Acompanhada por João Pereira. Refere dor há 3 dias. RG: 12.345.678-9";
        var r = Anonymizer.Anonymize(text, new AnonymizeOptions());
        Assert.DoesNotContain("Maria", r.Text);
        Assert.DoesNotContain("João Pereira", r.Text);
        Assert.DoesNotContain("529.982", r.Text);
        Assert.DoesNotContain("98765", r.Text);
        Assert.DoesNotContain("gmail", r.Text);
        Assert.DoesNotContain("01310", r.Text);
        Assert.DoesNotContain("1985", r.Text);
        Assert.DoesNotContain("345.678", r.Text);
        Assert.Contains("Refere dor há 3 dias", r.Text);
        Assert.Contains("Paciente: [NOME]", r.Text);
        Assert.Equal(1, r.Counts["CPF"]);
        Assert.Equal(2, r.Counts["NOME"]);
    }

    [Fact]
    public void Anonymize_ExtraTermsAndBlocks()
    {
        var r = Anonymizer.Anonymize("Internado no Hospital Santa Rita, prontuário 445566.",
            new AnonymizeOptions { ExtraTerms = "Hospital Santa Rita\n445566", UseLabels = false, Names = false });
        Assert.DoesNotContain("Santa Rita", r.Text);
        Assert.DoesNotContain("445566", r.Text);
        Assert.Contains("█", r.Text);
        Assert.Equal(2, r.Total);
    }
}
