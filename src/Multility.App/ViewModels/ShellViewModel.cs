using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Media;
using Multility.Core;
using Multility.Core.Pdf;
using Multility.Core.Tools;

namespace Multility.App.ViewModels;

/// <summary>Item da barra lateral (Início, Favoritos, Recentes ou uma categoria).</summary>
public sealed class NavItemViewModel(string id, string label, Geometry icon, Brush tint, Func<string> count) : Observable
{
    private bool _isSelected;

    public string Id { get; } = id;
    public string Label { get; } = label;
    public Geometry Icon { get; } = icon;
    public Brush Tint { get; } = tint;
    public string Count => count();
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

    public void RefreshCount() => Raise(nameof(Count));
}

/// <summary>Cartão de ferramenta (grade, busca e sugestões).</summary>
public sealed class ToolCardViewModel : Observable
{
    private readonly ShellViewModel _shell;

    public ToolCardViewModel(ToolInfo tool, ShellViewModel shell)
    {
        Tool = tool;
        _shell = shell;
        var category = ToolCatalog.Category(tool.CategoryId);
        Icon = Icons.ForTool(tool.Id, tool.CategoryId);
        CategoryName = category.Name;
        Tint = ShellViewModel.BrushFrom(category.Accent);
        TintSoft = ShellViewModel.BrushFrom(category.Accent, 0x26);
        OpenCommand = new RelayCommand(_ => _shell.OpenTool(Tool));
        ToggleFavoriteCommand = new RelayCommand(_ => _shell.ToggleFavorite(Tool.Id));
    }

    public ToolInfo Tool { get; }
    public string Name => Tool.Name;
    public string Description => Tool.Description;
    public bool IsAvailable => Tool.IsAvailable;
    public Geometry Icon { get; }
    public string CategoryName { get; }
    public Brush Tint { get; }
    /// <summary>Cor da categoria translúcida, para o fundo do selo do ícone.</summary>
    public Brush TintSoft { get; }
    public bool IsFavorite => _shell.Prefs.IsFavorite(Tool.Id);
    public RelayCommand OpenCommand { get; }
    public RelayCommand ToggleFavoriteCommand { get; }

    public void RefreshFavorite() => Raise(nameof(IsFavorite));
}

/// <summary>Grupo de cartões de uma seção: "Favoritos", uma categoria... Sem título, só a grade.</summary>
public sealed class ToolGroupViewModel(string title, Geometry? icon, Brush? tint) : Observable
{
    public string Title { get; } = title;
    public bool HasTitle => Title.Length > 0;
    public Geometry? Icon { get; } = icon;
    public Brush? Tint { get; } = tint;
    public ObservableCollection<ToolCardViewModel> Tools { get; } = [];
    public bool HasTools => Tools.Count > 0;

    public void Fill(IEnumerable<ToolCardViewModel> tools)
    {
        Tools.Clear();
        foreach (var t in tools) Tools.Add(t);
        Raise(nameof(HasTools));
    }
}

/// <summary>Estado do painel: navegação, busca Ctrl+K, área de soltar universal e ferramenta aberta.</summary>
public sealed class ShellViewModel : Observable
{
    private readonly string _prefsPath;
    private NavItemViewModel _selectedNav;
    private string _sectionTitle = "";
    private string _sectionSubtitle = "";
    private object? _currentTool;
    private string _currentToolName = "";
    private string _currentToolDescription = "";
    private Geometry _currentIcon = Icons.Get("grid");
    private Brush _currentTint = BrushFrom("#FFB070");
    private Brush _currentTintSoft = BrushFrom("#FFB070", 0x26);
    private bool _isPaletteOpen;
    private string _paletteQuery = "";
    private ToolCardViewModel? _paletteSelection;
    private string[] _droppedPaths = [];
    private string _dropTitle = DefaultDropTitle;
    private string _dropSubtitle = "";
    private string? _notice;

    public ShellViewModel(ConverterViewModel converter, string? prefsPath = null)
    {
        Converter = converter;
        Pdf = new PdfToolViewModel();
        PdfPages = new PdfPagesViewModel();
        Images = new ImageToolViewModel();
        Media = new MediaToolViewModel();
        Text = new TextToolViewModel();
        Diff = new DiffViewModel();
        Markdown = new MarkdownViewModel();
        Metadata = new MetadataToolViewModel();
        Passwords = new PasswordViewModel();
        Hashes = new HashViewModel();
        // Utilidades
        Units = new UnitConverterViewModel();
        Dates = new DateCalcViewModel();
        Qr = new QrCodeViewModel();
        Calculator = new CalculatorViewModel();
        Ocr = new OcrToolViewModel();
        Quick = new QuickConvertViewModel();
        _prefsPath = prefsPath ?? UserPrefs.DefaultPath;
        Prefs = UserPrefs.Load(_prefsPath);
        // Ferramentas que não existem mais (ou ids antigos) não contam nos favoritos nem nos recentes.
        Prefs.RemoveUnknown(id => ToolCatalog.ById(id) is not null);
        // O Conversor lembra o último formato escolhido para cada tipo de arquivo.
        Converter.RememberedFormats = Prefs.ConverterFormats;
        Converter.RememberedFormatsChanged += (_, _) => SavePrefs();

        var neutral = BrushFrom("#D5DBE8");
        Nav.Add(new NavItemViewModel("home", "Início", Icons.Get("home"), neutral, () => ""));
        // Conversor: abre direto a tela de conversão (não uma grade de cartões).
        Nav.Add(new NavItemViewModel(ToolCatalog.ConverterId, "Conversor", Icons.Get("convert"), BrushFrom(ToolCatalog.Category("utilities").Accent), () => ""));
        Nav.Add(new NavItemViewModel("favorites", "Favoritos", Icons.Get("star"), BrushFrom("#FFB070"), () => Prefs.Favorites.Count.ToString()));
        Nav.Add(new NavItemViewModel("recents", "Recentes", Icons.Get("history"), neutral, () => ""));
        foreach (var c in ToolCatalog.Categories)
        {
            var count = ToolCatalog.InCategory(c.Id).Count.ToString();
            Categories.Add(new NavItemViewModel(c.Id, c.Name, Icons.ForCategory(c.Id), BrushFrom(c.Accent), () => count));
        }

        _dropSubtitle = DefaultDropSubtitle;
        _selectedNav = Nav[0];
        SelectNavCommand = new RelayCommand(p =>
        {
            if (p is not NavItemViewModel n) return;
            if (n.Id == ToolCatalog.ConverterId) OpenTool(ToolCatalog.ById(ToolCatalog.ConverterId)!);
            else Select(n);
        });
        OpenPaletteCommand = new RelayCommand(_ => OpenPalette());
        ClosePaletteCommand = new RelayCommand(_ => IsPaletteOpen = false);
        CloseToolCommand = new RelayCommand(_ => CloseTool());
        ClearDropCommand = new RelayCommand(_ => ClearDrop());
        Select(_selectedNav);
    }

    public UserPrefs Prefs { get; }

    /// <summary>Alguma ferramenta está processando arquivos (para confirmar antes de sair).</summary>
    public bool IsAnyBusy =>
        Converter.IsBusy || Quick.IsBusy || Pdf.IsBusy || Images.IsBusy || Media.IsBusy || Metadata.IsBusy || Ocr.IsBusy || PdfPages.IsBusy;

    public void SavePrefs() => Prefs.Save(_prefsPath);
    public ConverterViewModel Converter { get; }
    public PdfToolViewModel Pdf { get; }
    public PdfPagesViewModel PdfPages { get; }
    public ImageToolViewModel Images { get; }
    public MediaToolViewModel Media { get; }
    public TextToolViewModel Text { get; }
    public DiffViewModel Diff { get; }
    public MarkdownViewModel Markdown { get; }
    public MetadataToolViewModel Metadata { get; }
    public PasswordViewModel Passwords { get; }
    public HashViewModel Hashes { get; }
    public UnitConverterViewModel Units { get; }
    public DateCalcViewModel Dates { get; }
    public QrCodeViewModel Qr { get; }
    public CalculatorViewModel Calculator { get; }
    public OcrToolViewModel Ocr { get; }
    public QuickConvertViewModel Quick { get; }

    public ObservableCollection<NavItemViewModel> Nav { get; } = [];
    public ObservableCollection<NavItemViewModel> Categories { get; } = [];
    /// <summary>Cartões da seção selecionada: no Início, um grupo por categoria; nas outras, um só.</summary>
    public ObservableCollection<ToolGroupViewModel> Groups { get; } = [];
    public ObservableCollection<ToolCardViewModel> Suggestions { get; } = [];
    public ObservableCollection<ToolCardViewModel> PaletteResults { get; } = [];

    public RelayCommand SelectNavCommand { get; }
    public RelayCommand OpenPaletteCommand { get; }
    public RelayCommand ClosePaletteCommand { get; }
    public RelayCommand CloseToolCommand { get; }
    public RelayCommand ClearDropCommand { get; }

    public string SectionTitle { get => _sectionTitle; private set => Set(ref _sectionTitle, value); }
    public string SectionSubtitle { get => _sectionSubtitle; private set => Set(ref _sectionSubtitle, value); }
    public string EmptyTitle => _selectedNav.Id == "favorites" ? "Nenhum favorito ainda" : "Nenhuma ferramenta aberta ainda";
    public string EmptyText => _selectedNav.Id == "favorites"
        ? "Passe o mouse sobre uma ferramenta e clique na estrela para fixá-la aqui."
        : "As ferramentas que você abrir aparecem aqui, da mais recente para a mais antiga.";
    public Geometry SectionIcon => _selectedNav.Icon;
    public Brush SectionTint => _selectedNav.Tint;
    public bool IsSectionEmpty => _selectedNav.Id != "home" && Groups.All(g => g.Tools.Count == 0);
    public bool ShowDropZone => _selectedNav.Id == "home";

    /// <summary>Conteúdo da ferramenta aberta; null mostra a seção selecionada.</summary>
    public object? CurrentTool
    {
        get => _currentTool;
        private set
        {
            if (Set(ref _currentTool, value)) Raise(nameof(IsToolOpen));
        }
    }

    public bool IsToolOpen => CurrentTool is not null;
    // Cabeçalho da ferramenta aberta: ícone na cor da categoria, nome e descrição.
    public string CurrentToolName { get => _currentToolName; private set => Set(ref _currentToolName, value); }
    public string CurrentToolDescription { get => _currentToolDescription; private set => Set(ref _currentToolDescription, value); }
    public Geometry CurrentIcon { get => _currentIcon; private set => Set(ref _currentIcon, value); }
    public Brush CurrentTint { get => _currentTint; private set => Set(ref _currentTint, value); }
    public Brush CurrentTintSoft { get => _currentTintSoft; private set => Set(ref _currentTintSoft, value); }

    public string DropTitle { get => _dropTitle; private set => Set(ref _dropTitle, value); }
    public string DropSubtitle { get => _dropSubtitle; private set => Set(ref _dropSubtitle, value); }
    public bool HasDrop => _droppedPaths.Length > 0;

    /// <summary>Mensagem curta mostrada no rodapé (ex.: "Em breve").</summary>
    public string? Notice
    {
        get => _notice;
        set
        {
            if (Set(ref _notice, value)) Raise(nameof(HasNotice));
        }
    }

    public bool HasNotice => !string.IsNullOrEmpty(Notice);

    public bool IsPaletteOpen
    {
        get => _isPaletteOpen;
        set
        {
            if (!Set(ref _isPaletteOpen, value)) return;
            if (value)
            {
                PaletteQuery = "";
                RefreshPalette();
            }
        }
    }

    public string PaletteQuery
    {
        get => _paletteQuery;
        set
        {
            if (Set(ref _paletteQuery, value ?? "")) RefreshPalette();
        }
    }

    public ToolCardViewModel? PaletteSelection { get => _paletteSelection; set => Set(ref _paletteSelection, value); }

    public void OpenPalette() => IsPaletteOpen = true;

    public void MovePaletteSelection(int delta)
    {
        if (PaletteResults.Count == 0) return;
        var i = PaletteSelection is null ? -1 : PaletteResults.IndexOf(PaletteSelection);
        i = Math.Clamp(i + delta, 0, PaletteResults.Count - 1);
        PaletteSelection = PaletteResults[i];
    }

    public void ActivatePaletteSelection()
    {
        var target = PaletteSelection ?? PaletteResults.FirstOrDefault();
        if (target is null) return;
        IsPaletteOpen = false;
        OpenTool(target.Tool);
    }

    private void RefreshPalette()
    {
        PaletteResults.Clear();
        foreach (var t in ToolCatalog.Search(PaletteQuery)) PaletteResults.Add(new ToolCardViewModel(t, this));
        PaletteSelection = PaletteResults.FirstOrDefault();
        Raise(nameof(IsPaletteEmpty));
    }

    public bool IsPaletteEmpty => PaletteResults.Count == 0;

    public void Select(NavItemViewModel item)
    {
        foreach (var n in Nav.Concat(Categories)) n.IsSelected = n == item;
        _selectedNav = item;
        CurrentTool = null;

        Groups.Clear();
        switch (item.Id)
        {
            case "home":
                AddGroup("Favoritos", Icons.Get("star"), Nav.First(n => n.Id == "favorites").Tint, FavoriteTools());
                foreach (var c in Categories) AddGroup(c.Label, c.Icon, c.Tint, ToolCatalog.InCategory(c.Id));
                SectionTitle = "Início";
                SectionSubtitle = "";
                break;
            case "favorites":
                AddGroup("", null, null, FavoriteTools());
                SectionTitle = "Favoritos";
                SectionSubtitle = "Clique na estrela de uma ferramenta para pôr ou tirar daqui";
                break;
            case "recents":
                AddGroup("", null, null, Prefs.Recents.Select(ToolCatalog.ById).OfType<ToolInfo>());
                SectionTitle = "Recentes";
                SectionSubtitle = "Últimas ferramentas abertas";
                break;
            default:
                var tools = ToolCatalog.InCategory(item.Id);
                AddGroup("", null, null, tools);
                SectionTitle = item.Label;
                SectionSubtitle = $"{tools.Count} ferramentas";
                break;
        }
        Raise(nameof(IsSectionEmpty));
        Raise(nameof(EmptyTitle));
        Raise(nameof(EmptyText));
        Raise(nameof(SectionIcon));
        Raise(nameof(SectionTint));
        Raise(nameof(ShowDropZone));
    }

    private void AddGroup(string title, Geometry? icon, Brush? tint, IEnumerable<ToolInfo> tools)
    {
        var group = new ToolGroupViewModel(title, icon, tint);
        group.Fill(tools.Select(t => new ToolCardViewModel(t, this)));
        Groups.Add(group);
    }

    private IEnumerable<ToolInfo> FavoriteTools() => Prefs.Favorites.Select(ToolCatalog.ById).OfType<ToolInfo>();

    public void ToggleFavorite(string toolId)
    {
        Prefs.ToggleFavorite(toolId);
        Prefs.Save(_prefsPath);
        foreach (var card in Groups.SelectMany(g => g.Tools).Concat(Suggestions).Concat(PaletteResults).Where(c => c.Tool.Id == toolId))
            card.RefreshFavorite();
        Nav.First(n => n.Id == "favorites").RefreshCount();
        // Só o grupo de favoritos muda; o resto da tela (e a rolagem) fica no lugar.
        if (_selectedNav.Id is "home" or "favorites") Groups[0].Fill(FavoriteTools().Select(t => new ToolCardViewModel(t, this)));
        Raise(nameof(IsSectionEmpty));
    }

    /// <summary>Arquivos soltos na janela fora de uma ferramenta: mostra sugestões no Início.</summary>
    public void HandleDrop(IEnumerable<string> paths)
    {
        var raw = paths.ToList();
        // Ferramenta de fila aberta: ela mesma abre as pastas e fica só com os tipos que aceita.
        if (CurrentTool is FileToolViewModel { IsBusy: false } queueTool)
        {
            queueTool.AddPaths(raw);
            return;
        }
        // Conversor: reconhece o tipo de cada arquivo (de pastas, só os convertíveis entram).
        if (CurrentTool is ConverterViewModel converter)
        {
            if (converter.AddPaths(raw) is { } message) Notice = message;
            return;
        }

        var (list, truncated) = InputFiles.Expand(raw);
        var files = list.ToArray();
        if (files.Length == 0)
        {
            Notice = "Nenhum arquivo encontrado (a pasta está vazia ou o arquivo não existe mais).";
            return;
        }
        if (truncated) Notice = $"Muitos arquivos: só os primeiros {InputFiles.DefaultMax:N0} foram considerados.";

        if (CurrentTool is FileToolViewModel)
        {
            Notice = "Espere terminar para adicionar mais arquivos.";
            return;
        }
        if (CurrentTool is PdfPagesViewModel pages)
        {
            pages.AddPaths(files);
            return;
        }
        if (CurrentTool is HashViewModel hashes)
        {
            hashes.AddPaths(files);
            return;
        }
        if (CurrentTool is ITextFileTarget textTarget)
        {
            textTarget.LoadFiles(files);
            return;
        }
        if (CurrentTool is QrCodeViewModel qr)
        {
            qr.LoadFiles(files);
            return;
        }

        _droppedPaths = files;
        var kinds = files.Select(FileKinds.Detect).ToList();
        var groups = kinds.GroupBy(k => k).OrderByDescending(g => g.Count()).ToList();

        DropTitle = files.Length == 1
            ? $"{Path.GetFileName(files[0])} · {FileKinds.Describe(kinds[0])}"
            : $"{files.Length} arquivos · " + string.Join(", ", groups.Select(g => $"{g.Count()} {FileKinds.Describe(g.Key, g.Count())}"));

        Suggestions.Clear();
        foreach (var t in ToolCatalog.SuggestFor(kinds)) Suggestions.Add(new ToolCardViewModel(t, this));
        DropSubtitle = Suggestions.Count > 0
            ? "Escolha o que fazer com " + (files.Length == 1 ? "ele" : "eles")
            : "Ainda não há ferramenta para este tipo de arquivo";

        Raise(nameof(HasDrop));
        if (_selectedNav.Id != "home") Select(Nav[0]);
        CurrentTool = null;
    }

    private const string DefaultDropTitle = "Solte arquivos para começar";

    private string DefaultDropSubtitle =>
        "O Multility reconhece o tipo e mostra o que dá para fazer."
        + (Prefs.WheelKey == "off" ? "" : $" No Explorer, toque {Wheel.WheelController.KeyLabel(Prefs.WheelKey)} enquanto arrasta para abrir a roda de formatos.");

    /// <summary>Troca (e salva) a tecla da roda; atualiza a dica do Início.</summary>
    public void SetWheelKey(string key)
    {
        Prefs.WheelKey = key;
        SavePrefs();
        if (!HasDrop) DropSubtitle = DefaultDropSubtitle;
    }

    /// <summary>Fatia "Mais opções" da roda: mostra no Início todas as ferramentas que servem para os arquivos.</summary>
    public void SuggestFor(IEnumerable<string> paths)
    {
        CurrentTool = null; // com uma ferramenta aberta, os arquivos iriam para a fila dela
        HandleDrop(paths);
    }

    private void ClearDrop()
    {
        _droppedPaths = [];
        Suggestions.Clear();
        DropTitle = DefaultDropTitle;
        DropSubtitle = DefaultDropSubtitle;
        Raise(nameof(HasDrop));
    }

    public void OpenTool(ToolInfo tool)
    {
        if (!tool.IsAvailable)
        {
            Notice = $"{tool.Name} chega numa próxima versão.";
            return;
        }

        Notice = null;
        Prefs.Touch(tool.Id);
        Prefs.Save(_prefsPath);

        if (tool.Id == "reorder-pdf")
        {
            PdfPages.AddPaths(_droppedPaths);
            ClearDrop();
            Show(tool, PdfPages);
            return;
        }

        FileToolViewModel? target = PdfToolRunner.ToolIds.Contains(tool.Id) ? Pdf
            : Core.Images.ImageToolRunner.ToolIds.Contains(tool.Id) ? Images
            : tool.Id == "strip-metadata" ? Metadata
            : Core.Media.MediaToolRunner.ToolIds.Contains(tool.Id) ? Media
            : tool.Id == "ocr-pdf" ? Ocr
            : null;
        if (target is not null)
        {
            // A mesma tela atende várias ferramentas: enquanto processa, não troca (o título mudaria e as opções não).
            if (target.IsBusy && target.Tool.Id != tool.Id)
            {
                Notice = $"{target.Tool.Name} ainda está processando. Abra {tool.Name} quando terminar.";
                Show(target.Tool, target);
                return;
            }
            target.Configure(tool);
            var files = _droppedPaths.Where(target.Accepts).ToList();
            if (files.Count > 0) target.AddPaths(files);
            ClearDrop();
            Show(tool, target);
            return;
        }

        ITextFileTarget? textTool = TextToolViewModel.ToolIds.Contains(tool.Id) ? Text
            : tool.Id == "diff-text" ? Diff
            : tool.Id == "markdown" ? Markdown
            : null;
        if (textTool is not null)
        {
            if (textTool is TextToolViewModel t) t.Configure(tool);
            var textFiles = _droppedPaths.Where(p => FileKinds.Detect(p) == FileKind.Text).ToList();
            if (textFiles.Count > 0) textTool.LoadFiles(textFiles);
            ClearDrop();
            Show(tool, textTool);
            return;
        }

        if (tool.Id == "password")
        {
            ClearDrop();
            Show(tool, Passwords);
            return;
        }
        if (tool.Id == "file-hash")
        {
            if (_droppedPaths.Length > 0) Hashes.AddPaths(_droppedPaths);
            ClearDrop();
            Show(tool, Hashes);
            return;
        }

        // Utilidades: ferramentas de painel; o QR Code lê a imagem solta.
        object? utility = tool.Id switch
        {
            "unit-converter" => Units,
            "date-calc" => Dates,
            "qr-code" => Qr,
            "calculator" => Calculator,
            _ => null,
        };
        if (utility is not null)
        {
            var images = _droppedPaths.Where(p => FileKinds.Detect(p) == FileKind.Image).ToList();
            if (utility == Qr && images.Count > 0) Qr.LoadFiles(images);
            ClearDrop();
            Show(tool, utility);
            return;
        }

        // Conversor e as ferramentas de conversão do catálogo: a mesma tela, com o formato pré-selecionado quando faz sentido.
        switch (tool.Id)
        {
            case ToolCatalog.ConverterId:
            case "convert-image":
            case "convert-media":
                Converter.Configure();
                break;
            case "extract-audio":
                Converter.Configure(new Dictionary<SourceKind, string> { [SourceKind.Video] = "mp3" });
                break;
            default:
                Notice = $"{tool.Name} ainda não está disponível.";
                return;
        }

        // O Conversor recebe tudo o que foi solto (o que ele não converte aparece como "Formato não suportado");
        // as outras ficam só com os tipos que aceitam.
        var accepted = tool.Id == ToolCatalog.ConverterId
            ? _droppedPaths.ToList()
            : _droppedPaths.Where(p => tool.AcceptsKind(FileKinds.Detect(p))).ToList();
        if (accepted.Count > 0 && Converter.AddPaths(accepted) is { } message) Notice = message;
        ClearDrop();

        Show(tool, Converter);
    }

    /// <summary>Mostra a tela da ferramenta, com o cabeçalho dela e a categoria marcada na barra lateral.</summary>
    private void Show(ToolInfo tool, object screen)
    {
        var category = ToolCatalog.Category(tool.CategoryId);
        CurrentToolName = tool.Name;
        CurrentToolDescription = tool.Description;
        CurrentIcon = Icons.ForTool(tool.Id, tool.CategoryId);
        CurrentTint = BrushFrom(category.Accent);
        CurrentTintSoft = BrushFrom(category.Accent, 0x26);
        CurrentTool = screen;
        HighlightNav(tool.Id == ToolCatalog.ConverterId ? tool.Id : tool.CategoryId);
    }

    /// <summary>Tela das conversões pedidas pelo menu do Explorer (não é uma ferramenta do catálogo).</summary>
    public void OpenQuick()
    {
        IsPaletteOpen = false;
        HighlightNav(_selectedNav.Id);
        var accent = ToolCatalog.Category("utilities").Accent;
        CurrentToolName = "Conversões rápidas";
        CurrentToolDescription = "Pedidas pelo menu do botão direito do Explorer. O resultado fica ao lado do original.";
        CurrentIcon = Icons.Convert;
        CurrentTint = BrushFrom(accent);
        CurrentTintSoft = BrushFrom(accent, 0x26);
        CurrentTool = Quick;
    }

    /// <summary>Marca um item da barra lateral sem trocar a seção (fechar a ferramenta volta para ela).</summary>
    private void HighlightNav(string id)
    {
        foreach (var n in Nav.Concat(Categories)) n.IsSelected = n.Id == id;
    }

    private void CloseTool()
    {
        CurrentTool = null;
        Select(_selectedNav);
    }

    public static Brush BrushFrom(string hex, byte? alpha = null)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex)!;
        if (alpha is { } a) color.A = a;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
