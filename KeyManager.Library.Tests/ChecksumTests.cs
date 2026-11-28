using Leosac.KeyManager.Library.KeyGen;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class ChecksumTests
    {
        [TestMethod]
        [DataRow(null, "A9993E364706816ABA3E25717850C26C9CD0D89D")]
        [DataRow("73616C74", "F9EA891322CB966530FF146DCC6AB089F670C9EB")]
        public void Sha1_UsesSaltBeforeKey(string? salt, string expected)
        {
            var checksum = new Sha1Checksum();

            Assert.AreEqual(expected, checksum.ComputeKCV("", "616263", salt));
        }

        [TestMethod]
        [DataRow(null, "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD")]
        [DataRow("73616C74", "3681099918BE28C95B81E27E7E5C2E4C6A6DEA566D2D10E7F49139EBB779EB6F")]
        public void Sha256_UsesSaltBeforeKey(string? salt, string expected)
        {
            var checksum = new Sha256Checksum();

            Assert.AreEqual(expected, checksum.ComputeKCV("", "616263", salt));
        }

        [TestMethod]
        [DataRow(null, "A9993E")]
        [DataRow("73616C74", "F9EA89")]
        public void Sha1Kcv_ReturnsFirstThreeBytesOfSaltedDigest(string? salt, string expected)
        {
            var checksum = new Sha1KCVChecksum();

            Assert.AreEqual(expected, checksum.ComputeKCV("", "616263", salt));
        }

        [TestMethod]
        public void SymmetricAlgorithm_AesCbcMatchesNistVector()
        {
            var key = new Key(["AES"], 128, "2B7E151628AED2A6ABF7158809CF4F3C");
            var cipher = KeyHelper.GetSymmetricAlgorithm(key, System.Security.Cryptography.CipherMode.CBC, true);
            Assert.IsNotNull(cipher);
            var parameters = new Org.BouncyCastle.Crypto.Parameters.ParametersWithIV(
                new Org.BouncyCastle.Crypto.Parameters.KeyParameter(Convert.FromHexString(key.Materials.Single().Value)),
                Convert.FromHexString("000102030405060708090A0B0C0D0E0F"));
            cipher.Init(true, parameters);

            var encrypted = cipher.DoFinal(Convert.FromHexString("6BC1BEE22E409F96E93D7E117393172A"));

            Assert.AreEqual("7649ABAC8119B246CEE98E9B12E9197D", Convert.ToHexString(encrypted));
            cipher.Init(false, parameters);
            Assert.AreEqual("6BC1BEE22E409F96E93D7E117393172A", Convert.ToHexString(cipher.DoFinal(encrypted)));
            Assert.AreEqual(16u, KeyHelper.GetBlockSize(key.Tags));
            Assert.IsNull(KeyHelper.GetSymmetricAlgorithm(new Key(["unknown"], 128)));
        }
    }
}
