using System.Security.Cryptography;
using System.Text;
using Kora.Core.Providers;

namespace Kora.Testing;

/// <summary>Deterministic per-model bindings for catalogue fixtures; distinct inputs give distinct bindings.</summary>
internal static class TestModelBindings
{
    internal static ProviderModelBinding For(string model, string variant = "") =>
        new(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("test-binding\n" + model + "\n" + variant))));
}
