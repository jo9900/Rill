using Rill.Core.Audio;
using Rill.Core.Engine;
using Rill.Windows;

// A helper for the end-to-end tests, which treat it like any other app.
//   Rill.Tone          plays a steady 440 Hz tone on the default output until its input closes
//   Rill.Tone listen   prints the loudest sample of all computer sound over two seconds
const double frequency = 440;
const float amplitude = 0.25f;

using var backend = new WindowsAudioBackend();

if (args is ["listen"])
{
    float peak = 0;
    long frames = 0;
    using (backend.CaptureSystem(block =>
    {
        frames += block.Length / AudioFormat.Channels;
        foreach (float sample in block) peak = Math.Max(peak, Math.Abs(sample));
    }))
    {
        Thread.Sleep(2000);
    }
    Console.Error.WriteLine($"{frames} frames");
    Console.WriteLine(peak.ToString(System.Globalization.CultureInfo.InvariantCulture));
    return;
}

AudioDevice output = backend.GetDevices().First(device => device is { Flow: DeviceFlow.Render, IsDefault: true });
long frame = 0;
using IAudioStream stream = backend.Render(output.Id, block =>
{
    for (int i = 0; i < block.Length; i += AudioFormat.Channels, frame++)
    {
        block[i] = block[i + 1] = amplitude * (float)Math.Sin(2 * Math.PI * frequency * frame / AudioFormat.SampleRate);
    }
});
Console.WriteLine("playing");
Console.In.ReadToEnd();
Console.WriteLine($"glitches {stream.Glitches}");
