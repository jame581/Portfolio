using Microsoft.JSInterop;

namespace Portfolio.Services;

/// <summary>JavaScript calls that must never take the page down with them.
/// They log to the normal console, because Blazor shows its error bar for anything on the error one.</summary>
public static class JsCalls
{
    public static async Task TryInvokeVoidAsync(this IJSRuntime js, string name, params object?[] args)
    {
        try { await js.InvokeVoidAsync(name, args); }
        catch (Exception e) when (e is JSException or JSDisconnectedException or OperationCanceledException) { Console.WriteLine($"{name}: {e.Message}"); }
    }

    public static async Task<T?> TryInvokeAsync<T>(this IJSRuntime js, string name, params object?[] args)
    {
        try { return await js.InvokeAsync<T>(name, args); }
        catch (Exception e) when (e is JSException or JSDisconnectedException or OperationCanceledException) { Console.WriteLine($"{name}: {e.Message}"); return default; }
    }
}
