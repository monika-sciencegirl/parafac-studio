using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using ParafacStudio.Bridge;

// Lets another program, such as the Mac app, use the engine.
// One JSON object per line. Requests arrive on standard input, answers leave on standard output. See README.md in this folder.

// Only answers may go to standard output, so anything else that is printed goes to standard error.
var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
Console.SetOut(Console.Error);

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
void Send(object message) { string line = JsonSerializer.Serialize(message, json); lock (output) output.WriteLine(line); }

var session = new Session();
var queue = new BlockingCollection<(int Id, JsonElement Request, CancellationTokenSource Stop)>();
var open = new ConcurrentDictionary<int, CancellationTokenSource>();

// Requests are handled one after another. Only "stop" and "help" are handled at once, in the loop below.
var worker = new Thread(() =>
{
    foreach (var (id, request, stop) in queue.GetConsumingEnumerable())
    {
        try
        {
            stop.Token.ThrowIfCancellationRequested();
            object? result = session.Handle(request, text => Send(new { id, type = "progress", text }), stop.Token);
            Send(new { id, type = "result", result });
        }
        catch (OperationCanceledException) { Send(new { id, type = "stopped", state = session.State() }); }
        catch (Exception e) { Send(new { id, type = "error", message = e.Message, state = session.State() }); }
        finally { open.TryRemove(id, out _); }
    }
}) { IsBackground = true };
worker.Start();

while (input.ReadLine() is { } line)
{
    if (string.IsNullOrWhiteSpace(line)) continue;
    int id = 0;
    try
    {
        var request = JsonDocument.Parse(line).RootElement;
        id = request.GetProperty("id").GetInt32();
        string? cmd = request.GetProperty("cmd").GetString();
        // The help does not touch the project, so it can be read during a calculation.
        if (cmd == "help") { Send(new { id, type = "result", result = MacHelp.Answer(request.TryGetProperty("question", out var q) ? q.GetString() ?? "" : "") }); continue; }
        // These do not need a project either.
        if (cmd == "describe") { Send(new { id, type = "result", result = Options.Describe() }); continue; }
        if (cmd == "about") { Send(new { id, type = "result", result = Session.About() }); continue; }
        if (cmd == "stop")
        {
            foreach (var s in open.Values) s.Cancel();
            Send(new { id, type = "result", result = (object?)null }); continue;
        }
        var stop = new CancellationTokenSource();
        if (!open.TryAdd(id, stop)) throw new ArgumentException($"The id {id} is already in use.");
        queue.Add((id, request, stop));
    }
    catch (Exception e) { Send(new { id, type = "error", message = "The request could not be read: " + e.Message }); }
}
// The other program has closed or crashed: leave at once, so no calculation goes on unseen.
return 0;
