namespace Multility.Core.Explorer;

/// <summary>
/// O que uma execução do Multility.exe pede: abrir arquivos na janela ou, com <see cref="ConvertTo"/>, convertê-los
/// direto. Também é a mensagem de uma linha entregue à instância já aberta.
/// </summary>
/// <param name="ConvertTo">Id do formato (<c>--convert=jpg</c>), ou null para abrir na janela.</param>
public sealed record LaunchRequest(string? ConvertTo, IReadOnlyList<string> Files)
{
    public const string ConvertOption = "--convert=";

    /// <summary>Lê a linha de comando; outras opções (<c>--tray</c>, <c>--open=</c>…) ficam de fora.</summary>
    public static LaunchRequest FromArgs(IEnumerable<string> args)
    {
        string? format = null;
        var files = new List<string>();
        foreach (var arg in args)
        {
            if (arg.StartsWith(ConvertOption, StringComparison.OrdinalIgnoreCase)) format = arg[ConvertOption.Length..];
            else if (!string.IsNullOrWhiteSpace(arg) && !arg.StartsWith("--", StringComparison.Ordinal)) files.Add(arg);
        }
        return new(string.IsNullOrWhiteSpace(format) ? null : format, files);
    }

    /// <summary>Linha para a outra instância, separada por tab (que não existe em nomes do Windows). Vazia = só mostrar a janela.</summary>
    public string ToLine() =>
        string.Join('\t', (ConvertTo is null ? [] : new[] { ConvertOption + ConvertTo }).Concat(Files.Select(Path.GetFullPath)));

    public static LaunchRequest FromLine(string? line) =>
        FromArgs((line ?? "").Split('\t', StringSplitOptions.RemoveEmptyEntries));
}
