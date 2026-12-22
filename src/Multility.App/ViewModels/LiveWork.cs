using System;
using System.Threading.Tasks;

namespace Multility.App.ViewModels;

/// <summary>
/// Recálculo ao vivo sem travar a tela: texto pequeno é calculado na hora; texto grande (colado de um PDF de várias páginas,
/// um log de megabytes), depois de uma pausa na digitação e fora da thread da interface. Só o último pedido é aplicado.
/// </summary>
public sealed class LiveWork
{
    /// <summary>Até este tamanho (caracteres), calcula na hora, na thread da interface.</summary>
    public const int ImmediateLimit = 60_000;

    private int _version;

    /// <summary>true enquanto um cálculo em segundo plano está pendente (para mostrar "Calculando…").</summary>
    public event Action<bool>? BusyChanged;

    /// <summary>
    /// <paramref name="work"/> deve usar só valores já copiados (strings, opções), nunca propriedades da tela.
    /// <paramref name="apply"/> e <paramref name="fail"/> rodam na thread da interface.
    /// </summary>
    public async void Run<T>(int size, Func<T> work, Action<T> apply, Action<Exception> fail)
    {
        var version = ++_version;
        if (size <= ImmediateLimit)
        {
            BusyChanged?.Invoke(false);
            T result;
            try { result = work(); }
            catch (Exception ex) { fail(ex); return; }
            apply(result);
            return;
        }

        BusyChanged?.Invoke(true);
        try
        {
            // Pausa proporcional ao tamanho: digitar num texto de 5 MB não recalcula a cada tecla.
            await Task.Delay(size > 1_000_000 ? 450 : 220);
            if (version != _version) return;
            var result = await Task.Run(work);
            if (version != _version) return;
            apply(result);
        }
        catch (Exception ex)
        {
            if (version == _version) fail(ex);
        }
        finally
        {
            if (version == _version) BusyChanged?.Invoke(false);
        }
    }

    /// <summary>Descarta o cálculo pendente (ex.: a entrada foi limpa).</summary>
    public void Cancel()
    {
        _version++;
        BusyChanged?.Invoke(false);
    }
}
