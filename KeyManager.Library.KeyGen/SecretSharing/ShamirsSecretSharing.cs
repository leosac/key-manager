using SecretSharingDotNet.Cryptography;
using SecretSharingDotNet.Cryptography.SecureInput;
using System.Numerics;

namespace Leosac.KeyManager.Library.KeyGen.SecretSharing
{
    public class ShamirsSecretSharing : SecretSharingBase
    {
        public override string Name => "Shamir's Secret Sharing";

        public override string[]? CreateFragments(byte[]? secret, int nbFragments)
        {
            if (secret == null || secret.Length == 0)
            {
                return null;
            }
            if (nbFragments < 3)
            {
                throw new ArgumentException("The number of fragments should at least be 3.", nameof(nbFragments));
            }
            var min = (int)Math.Ceiling((double)nbFragments * 2 / 3);
            using var splitter = new SecretSharingDotNet.Cryptography.ShamirsSecretSharing.SecretSplitter<BigInteger>();
            using var sharingSecret = new Secret<BigInteger>(secret);
            using var shares = splitter.MakeShares(min, nbFragments, sharingSecret);
            var fragments = new string[shares.Count];
            for (int i = 0; i < fragments.Length; ++i)
            {
                using var chars = shares[i].ToCharArray(true, false, ShareFormat.Extended);
                fragments[i] = new string(chars.PoolArray, 0, chars.Length);
            }
            return fragments;
        }

        public override byte[]? ComputeFragments(string[] fragments)
        {
            var gcd = new SecretSharingDotNet.Math.ExtendedEuclideanAlgorithm<BigInteger>();
            using var combine = new SecretSharingDotNet.Cryptography.ShamirsSecretSharing.SecretReconstructor<BigInteger>(gcd);
            using var lines = fragments.ToPinnedSecureShareLines();
            using var shares = Shares<BigInteger>.FromTextLines(lines);
            using var secret = combine.Reconstruction(shares);
            using var bytes = secret.ToByteArray();
            return bytes.PoolArray.AsSpan(0, bytes.Length).ToArray();
        }
    }
}
