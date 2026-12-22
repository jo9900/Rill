using Rill.Core.Audio;
using Rill.Core.Engine;
using Rill.Windows;

// Plays a steady 440 Hz tone on the default output until its input closes.
// The end-to-end tests capture it the way they would capture any other app.
const double frequency = 440;
const float amplitude = 0.25f;

using var backend = new WindowsAudioBackend();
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
