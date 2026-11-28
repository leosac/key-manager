using Leosac.KeyManager.Library.KeyGen.SecretSharing;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class SecretSharingValidationTests
    {
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void CreateFragments_RejectsInvalidCounts(bool xor)
        {
            SecretSharingBase sharing = xor ? new XorSecretSharing() : new ConcatSecretSharing();
            var secret = Convert.FromHexString("00112233");

            var tooFew = Assert.ThrowsExactly<ArgumentException>(() => sharing.CreateFragments(secret, 1));
            var tooMany = Assert.ThrowsExactly<ArgumentException>(() => sharing.CreateFragments(secret, 5));
            Assert.AreEqual("nbFragments", tooFew.ParamName);
            Assert.AreEqual("nbFragments", tooMany.ParamName);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void CreateFragments_EmptySecretHasNoFragments(bool xor)
        {
            SecretSharingBase sharing = xor ? new XorSecretSharing() : new ConcatSecretSharing();
            Assert.IsNull(sharing.CreateFragments(null, 2));
            Assert.IsNull(sharing.CreateFragments([], 2));
        }

        [TestMethod]
        public void Xor_AllFragmentsRequiredToRecoverKnownSecret()
        {
            var sharing = new XorSecretSharing();
            var secret = Convert.FromHexString("00112233445566778899AABBCCDDEEFF");
            var fragments = sharing.CreateFragments(secret, 3);
            Assert.IsNotNull(fragments);
            Assert.AreEqual(3, fragments.Length);
            Assert.IsTrue(fragments.All(f => f.Length == secret.Length * 2));
            CollectionAssert.AreEqual(secret, sharing.ComputeFragments(fragments));
        }

        [TestMethod]
        public void Concat_InvalidHexadecimalIsRejected()
        {
            var sharing = new ConcatSecretSharing();
            Assert.ThrowsExactly<FormatException>(() => sharing.ComputeFragments(["0011", "XX"]));
        }
    }
}
