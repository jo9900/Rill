using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Rill.Web;

/// <summary>
/// Plays sound from a web page inside this window. "audio" plays a 440 Hz
/// tone through an audio element; "speech" has the page read text aloud.
/// Reports what the page says on the standard output, and ends when the
/// standard input closes.
/// </summary>
internal static class Program
{
    private const string Page = """
        <!doctype html><title>Rill.Web</title><body><script>
        const say = text => window.chrome.webview.postMessage(text);
        function tone() {
          const rate = 48000, seconds = 60, count = rate * seconds;
          const data = new DataView(new ArrayBuffer(44 + count * 2));
          const text = (at, value) => [...value].forEach((c, i) => data.setUint8(at + i, c.charCodeAt(0)));
          text(0, 'RIFF'); data.setUint32(4, 36 + count * 2, true); text(8, 'WAVEfmt ');
          data.setUint32(16, 16, true); data.setUint16(20, 1, true); data.setUint16(22, 1, true);
          data.setUint32(24, rate, true); data.setUint32(28, rate * 2, true); data.setUint16(32, 2, true);
          data.setUint16(34, 16, true); text(36, 'data'); data.setUint32(40, count * 2, true);
          for (let i = 0; i < count; i++) data.setInt16(44 + i * 2, Math.sin(2 * Math.PI * 440 * i / rate) * 0.25 * 32767, true);
          const audio = new Audio(URL.createObjectURL(new Blob([data], { type: 'audio/wav' })));
          audio.loop = true;
          audio.onplaying = () => say('playing');
          audio.onerror = () => say('error audio element');
          audio.play().catch(error => say('error ' + error));
        }
        function speech() {
          const start = () => {
            const voices = speechSynthesis.getVoices();
            say('voices ' + voices.length + ' ' + voices.map(voice => voice.name + (voice.localService ? '' : ' (online)')).join(', '));
            if (voices.length === 0) { say('error no voices'); return; }
            const words = new SpeechSynthesisUtterance(Array(60).fill('The quick brown fox jumps over the lazy dog.').join(' '));
            words.onstart = () => say('playing');
            words.onerror = event => say('error ' + event.error);
            speechSynthesis.speak(words);
          };
          if (speechSynthesis.getVoices().length > 0) start();
          else { speechSynthesis.onvoiceschanged = () => { speechSynthesis.onvoiceschanged = null; start(); }; setTimeout(() => { if (speechSynthesis.getVoices().length === 0) say('error no voices'); }, 8000); }
        }
        MODE();
        </script></body>
        """;

    [STAThread]
    private static void Main(string[] arguments)
    {
        string mode = arguments.FirstOrDefault() == "speech" ? "speech" : "tone";
        Application.EnableVisualStyles();
        var view = new WebView2 { Dock = DockStyle.Fill };
        var form = new Form { Text = "Rill.Web", Width = 480, Height = 320 };
        form.Controls.Add(view);
        form.Load += async (_, _) =>
        {
            try
            {
                string data = Path.Combine(Path.GetTempPath(), "Rill.Web." + Environment.ProcessId);
                // A real app gets its first sound from a click; here nobody clicks.
                var options = new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required");
                await view.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, data, options));
                view.CoreWebView2.WebMessageReceived += (_, message) => Console.Out.WriteLine(message.TryGetWebMessageAsString());
                view.CoreWebView2.NavigateToString(Page.Replace("MODE", mode));
            }
            catch (Exception exception)
            {
                Console.Out.WriteLine("error " + exception.Message);
            }
        };
        new Thread(() =>
        {
            while (Console.In.ReadLine() is not null) { }
            form.BeginInvoke(form.Close);
        }) { IsBackground = true }.Start();
        Application.Run(form);
    }
}
