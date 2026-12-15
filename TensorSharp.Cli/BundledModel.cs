using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

namespace TensorSharp.Cli;

// Optional packaging experiment. Ordinary CLI builds have no bundled model.
internal static class BundledModel
{
    internal static string[] ApplyDefaults(string[] args)
    {
        var assembly = typeof(BundledModel).Assembly;
        string hash = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "BundledModelSha256")?.Value;
        if (hash == null || args.Any(a => a is "--help" or "-h") || HasOption(args, "--model") || HasOption(args, "--config"))
            return args;

        string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TensorSharp", "BundledModels", hash);
        Directory.CreateDirectory(cache);
        string path = Path.Combine(cache, "model.gguf");
        if (!File.Exists(path))
        {
            string temporary = Path.Combine(cache, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                Console.Error.WriteLine("Extracting bundled model to " + path);
                using (var source = assembly.GetManifestResourceStream("TensorSharp.BundledModel.gguf")
                    ?? throw new IOException("The bundled model resource is missing."))
                using (var destination = File.Create(temporary))
                    source.CopyTo(destination);
                Verify(temporary, hash);
                try { File.Move(temporary, path); }
                catch (IOException) when (File.Exists(path)) { Verify(path, hash); }
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
        else
        {
            Verify(path, hash);
        }

        string[] defaults = { "--model", path };
        if (!HasOption(args, "--backend")) defaults = [.. defaults, "--backend", "cpu"];
        if (!HasOption(args, "--max-tokens")) defaults = [.. defaults, "--max-tokens", "128"];
        if (args.Length == 0) defaults = [.. defaults, "--interactive"];
        return [.. defaults, .. args];
    }

    private static bool HasOption(string[] args, string option) =>
        args.Any(a => a.Equals(option, StringComparison.OrdinalIgnoreCase)
            || a.StartsWith(option + "=", StringComparison.OrdinalIgnoreCase));

    private static void Verify(string path, string expected)
    {
        using var file = File.OpenRead(path);
        if (!Convert.ToHexString(SHA256.HashData(file)).Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Bundled model checksum mismatch. Remove the cached file and retry: " + path);
    }
}
