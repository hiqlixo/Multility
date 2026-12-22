using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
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
    public async Task Hash_CancelsMidFileAndReadsFileOpenForWriting()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("mlt-hash-big").FullName, "grande.bin");
        await File.WriteAllBytesAsync(path, new byte[8 << 20]);

        // Outro programa com o arquivo aberto para escrita (log, planilha): ainda dá para ler.
        await using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            var reports = new List<double>();
            var h = await FileHasher.ComputeAsync(path, new SyncProgress(reports.Add));
            Assert.Equal(64, h.Sha256.Length);
            Assert.Equal(1, reports[^1], 6);
        }

        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress(v => { if (v > 0.2) cts.Cancel(); });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => FileHasher.ComputeAsync(path, progress, cts.Token));
    }

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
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
    public void Strip_Office_CustomPropsKeepPackageConsistent()
    {
        var dir = Directory.CreateTempSubdirectory("mlt-meta-custom").FullName;
        var input = Path.Combine(dir, "planilha.xlsx");
        using (var zip = ZipFile.Open(input, ZipArchiveMode.Create))
        {
            void Put(string name, string xml) { using var w = new StreamWriter(zip.CreateEntry(name).Open()); w.Write(xml); }
            Put("[Content_Types].xml", """<?xml version="1.0"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="xml" ContentType="application/xml"/><Override PartName="/docProps/custom.xml" ContentType="application/vnd.openxmlformats-officedocument.custom-properties+xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/></Types>""");
            Put("_rels/.rels", """<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/><Relationship Id="rId4" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/custom-properties" Target="docProps/custom.xml"/></Relationships>""");
            Put("docProps/custom.xml", """<?xml version="1.0"?><Properties><property name="Revisor">Dr. Henrique</property></Properties>""");
            Put("xl/workbook.xml", "<workbook/>");
        }
        File.SetAttributes(input, FileAttributes.ReadOnly);

        // Sem docProps/core.xml nem app.xml: não pode falhar.
        var output = Path.Combine(dir, "planilha_sem_metadados.xlsx");
        MetadataStripper.Strip(input, output);
        using (var result = ZipFile.OpenRead(output))
        {
            string Read(string name) { using var r = new StreamReader(result.GetEntry(name)!.Open()); return r.ReadToEnd(); }
            Assert.Null(result.GetEntry("docProps/custom.xml"));
            Assert.DoesNotContain("custom", Read("_rels/.rels"));
            Assert.Contains("xl/workbook.xml", Read("_rels/.rels"));
            Assert.DoesNotContain("custom.xml", Read("[Content_Types].xml"));
            Assert.Contains("/xl/workbook.xml", Read("[Content_Types].xml"));
        }
        Assert.False(File.GetAttributes(output).HasFlag(FileAttributes.ReadOnly));
        Assert.False(File.Exists(output + ".tmp"));
        File.SetAttributes(input, FileAttributes.Normal);
    }

    [Fact]
    public void Strip_Office_PasswordProtectedOrFake_ClearMessage()
    {
        var dir = Directory.CreateTempSubdirectory("mlt-meta-ole").FullName;
        var ole = Path.Combine(dir, "protegido.docx");
        File.WriteAllBytes(ole, [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0, 0]);
        var ex = Assert.Throws<ConversionException>(() => MetadataStripper.Strip(ole, Path.Combine(dir, "a.docx")));
        Assert.Contains("senha", ex.Message);

        var fake = Path.Combine(dir, "falso.pptx");
        File.WriteAllText(fake, "isto não é um zip");
        Assert.Throws<ConversionException>(() => MetadataStripper.Strip(fake, Path.Combine(dir, "b.pptx")));
        Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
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
    [Theory]
    [InlineData("CPF 52998224725 informado")]
    [InlineData("documento 529982247-25 informado")]
    [InlineData("documento 529 982 247 25 informado")]
    [InlineData("CPF: 123.456.789-00 informado")] // dígito verificador errado, mas com rótulo
    [InlineData("CPF 12345678900 informado")]
    public void Anonymize_CpfWithoutFormatting(string text)
    {
        var r = Anonymizer.Anonymize(text, new AnonymizeOptions { Names = false });
        Assert.Equal(1, r.Counts["CPF"]);
        Assert.Matches(@"^\S+ ?:? ?\[CPF\] informado$", r.Text);
    }

    [Fact]
    public void Anonymize_DoesNotHideOrdinaryNumbers()
    {
        // Números sem rótulo e sem dígito verificador válido ficam (doses, valores de exame).
        var text = "Hb 12,5 g/dL, plaquetas 250.000, dose 1.000 mg, glicemia 98, 12345678901 sem rótulo.";
        var r = Anonymizer.Anonymize(text, new AnonymizeOptions());
        Assert.Equal(text, r.Text);
        Assert.Equal(0, r.Total);
    }

    [Theory]
    [InlineData("Tel. fixo (11) 3333-4444.", "(11) 3333-4444")]
    [InlineData("Ligar 11 3456-7890 à tarde.", "3456-7890")]
    [InlineData("Recado: 2345 6789.", "2345 6789")]
    [InlineData("Celular +55 11 9 8765 4321.", "8765")]
    [InlineData("Celular 11987654321.", "11987654321")]
    public void Anonymize_LandlinesAndMobiles(string text, string hidden)
    {
        var r = Anonymizer.Anonymize(text, new AnonymizeOptions());
        Assert.DoesNotContain(hidden, r.Text);
    }

    [Fact]
    public void Anonymize_UppercaseRecord()
    {
        var text = "EVOLUÇÃO MÉDICA\nPACIENTE JOSE CARLOS DOS SANTOS REFERE DOR ABDOMINAL HÁ 3 DIAS.\n" +
                   "ACOMPANHADO POR MARIA APARECIDA DE SOUZA, ESPOSA.\nCONDUTA: MANTER ANALGESIA.\nPRONTUÁRIO: 0012345";
        var r = Anonymizer.Anonymize(text, new AnonymizeOptions());
        Assert.DoesNotContain("JOSE CARLOS", r.Text);
        Assert.DoesNotContain("SANTOS", r.Text);
        Assert.DoesNotContain("APARECIDA DE SOUZA", r.Text);
        Assert.DoesNotContain("0012345", r.Text);
        Assert.Contains("PACIENTE [NOME] REFERE DOR ABDOMINAL HÁ 3 DIAS.", r.Text);
        Assert.Contains("ACOMPANHADO POR [NOME], ESPOSA.", r.Text);
        // Linhas e palavras comuns em maiúsculas não viram nome.
        Assert.StartsWith("EVOLUÇÃO MÉDICA\n", r.Text);
        Assert.Contains("\nCONDUTA: MANTER ANALGESIA.\n", r.Text);
        Assert.Equal(2, r.Counts["NOME"]);
        Assert.Equal(1, r.Counts["REGISTRO"]);
    }

    [Theory]
    [InlineData("HDA: PACIENTE DO SEXO FEMININO, 45 ANOS, REFERE CEFALEIA HÁ 2 DIAS. NEGA FEBRE. LOSARTANA 50 MG 12/12H.")]
    [InlineData("EXAME FÍSICO: BEG, LOTE, ACIANÓTICA. PA 120X80 MMHG, FC 88 BPM, SAT 97%.")]
    [InlineData("Encaminhado ao Hospital São Paulo e à Santa Casa. Atendimento 2024. Leito 12.")]
    [InlineData("PAI: NÃO DECLARADO")]
    public void Anonymize_ClinicalTextWithoutPersonalData_IsUntouched(string text)
    {
        var r = Anonymizer.Anonymize(text, new AnonymizeOptions());
        Assert.Equal(text, r.Text);
    }

    [Fact]
    public void Anonymize_LabeledNameStopsAtSentenceEnd()
    {
        var r = Anonymizer.Anonymize("MÃE: MARIA JOSÉ DA CONCEIÇÃO. PAI: NÃO DECLARADO. RETORNO COM DR CARLOS EDUARDO.", new AnonymizeOptions());
        Assert.Equal("MÃE: [NOME]. PAI: NÃO DECLARADO. RETORNO COM DR [NOME].", r.Text);
        Assert.Equal("Médico: [NOME].", Anonymizer.Anonymize("Médico: Dr. José Lima.", new AnonymizeOptions()).Text);
    }

    [Fact]
    public void Anonymize_NameRunDoesNotCrossLines()
    {
        var r = Anonymizer.Anonymize("Acompanhante Maria Souza\nConduta Expectante", new AnonymizeOptions());
        Assert.Equal("Acompanhante [NOME]\nConduta Expectante", r.Text);
    }

    [Fact]
    public void Anonymize_LabeledCnsAndRgWithState()
    {
        var r = Anonymizer.Anonymize("CNS: 700 0000 0000 0001 · RG MG-12.345.678 · nascido em 1985-03-12",
            new AnonymizeOptions { Names = false });
        Assert.DoesNotContain("0000", r.Text);
        Assert.DoesNotContain("345", r.Text);
        Assert.DoesNotContain("1985", r.Text);
        Assert.Equal(1, r.Counts["CNS"]);
        Assert.Equal(1, r.Counts["RG"]);
        Assert.Equal(1, r.Counts["DATA"]);
    }

    [Fact]
    public void Summary_UsesPortuguesePlurals()
    {
        var r = Anonymizer.Anonymize("Maria Souza, João Pereira, Ana Lima. CPF 529.982.247-25. Tel 3333-4444 e 3333-5555.",
            new AnonymizeOptions());
        Assert.Equal("6 itens ocultos: 3 nomes, 2 telefones, 1 CPF. Revise antes de compartilhar.", r.Summary());
        Assert.Equal("Nenhum dado pessoal encontrado. Revise mesmo assim.", Anonymizer.Anonymize("nada aqui", new()).Summary());
        Assert.StartsWith("1 item oculto: 1 e-mail.", Anonymizer.Anonymize("a@b.com", new()).Summary());
    }
}
