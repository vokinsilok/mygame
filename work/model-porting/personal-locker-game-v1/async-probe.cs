using System.Threading.Tasks;
public static class AsyncProbe{public static async Task<object> Main(){await Task.Yield();return new{ok=true};}}
