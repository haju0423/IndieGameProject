// Windows Host prototype. Only the selected utterance is sent to the local language model process.
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Poker.Llm.Unity
{
    internal static class DealerSentenceAdvisor
    {
        internal static async Task<JObject> PredictAsync(string directory, string statement, CancellationToken cancellation)
        {
            string executable = Path.Combine(directory, "DealerLanguage.exe");
            if (!File.Exists(executable)) return null;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            deadline.CancelAfter(TimeSpan.FromSeconds(4));
            try
            {
                return await Task.Run(async () => {
                    deadline.Token.ThrowIfCancellationRequested();
                    var start = new ProcessStartInfo(executable) {
                        WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
                        Arguments = ". calibration.bin", RedirectStandardInput = true, RedirectStandardOutput = true,
                        StandardOutputEncoding = Encoding.UTF8
                    };
                    using var process = Process.Start(start);
                    using var stop = deadline.Token.Register(() => {
                        try { if (!process.HasExited) process.Kill(); }
                        catch (InvalidOperationException) { }
                    });
                    // Send escaped ASCII to make the pipe independent of the Host's active Windows code page.
                    string input = JsonConvert.SerializeObject(statement, new JsonSerializerSettings {
                        StringEscapeHandling = StringEscapeHandling.EscapeNonAscii
                    });
                    await process.StandardInput.WriteLineAsync(input);
                    process.StandardInput.Close();
                    string output = await process.StandardOutput.ReadToEndAsync();
                    process.WaitForExit();
                    deadline.Token.ThrowIfCancellationRequested();
                    return process.ExitCode == 0 ? JObject.Parse(output) : null;
                }, deadline.Token);
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { return null; }
            catch (Exception error) when (error is IOException || error is System.ComponentModel.Win32Exception || error is JsonException)
            {
                cancellation.ThrowIfCancellationRequested();
                return null;
            }
        }
    }
}
