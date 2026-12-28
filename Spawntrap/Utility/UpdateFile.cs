using System.Security.Cryptography;

namespace Spawntrap.Utility
{
    public static class UpdateFile
    {
        private const string Prefix = "sha256:";

        public static void Verify(string path, string? digest)
        {
            try
            {
                if (digest is null || !digest.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                    throw new ChecksumFailedException("GitHub gave no SHA-256 for this update");

                string expected = digest[Prefix.Length..];
                string actual;

                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(path))
                    actual = Convert.ToHexString(sha.ComputeHash(stream));

                if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
                    throw new ChecksumFailedException($"The update doesn't match GitHub's hash\n\nExpected: {expected}\nGot: {actual}");
            }
            catch
            {
                try { File.Delete(path); } catch { }
                throw;
            }
        }
    }
}