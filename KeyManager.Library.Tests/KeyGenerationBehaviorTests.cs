using System.Security.Cryptography;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class KeyGenerationBehaviorTests
    {
        [TestMethod]
        [DataRow(256u)]
        [DataRow(384u)]
        [DataRow(521u)]
        public void GenerateEcc_ProducesMatchingPrivateAndPublicKeys(uint size)
        {
            var key = new Key(["ECC"], size);
            key.Generate();
            Assert.AreEqual(2, key.Materials.Count);
            Assert.AreEqual(KeyMaterial.PRIVATE_KEY, key.Materials[0].Name);
            Assert.AreEqual(KeyMaterial.PUBLIC_KEY, key.Materials[1].Name);
            using var privateKey = ECDsa.Create();
            using var publicKey = ECDsa.Create();
            privateKey.ImportPkcs8PrivateKey(Convert.FromBase64String(key.Materials[0].Value), out _);
            publicKey.ImportSubjectPublicKeyInfo(Convert.FromBase64String(key.Materials[1].Value), out _);
            var message = new byte[] { 1, 2, 3, 4 };
            var signature = privateKey.SignData(message, HashAlgorithmName.SHA256);
            Assert.AreEqual((int)size, privateKey.KeySize);
            Assert.IsTrue(publicKey.VerifyData(message, signature, HashAlgorithmName.SHA256));
            message[0] ^= 1;
            Assert.IsFalse(publicKey.VerifyData(message, signature, HashAlgorithmName.SHA256));
        }

        [TestMethod]
        public void Generate_InvalidSizePreservesPreviousMaterial()
        {
            var key = new Key(["AES"], 128, "00112233445566778899AABBCCDDEEFF");

            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => key.Generate(120));

            Assert.AreEqual("00112233445566778899AABBCCDDEEFF", key.Materials.Single().Value);
        }

        [TestMethod]
        public void Generate_UnknownAlgorithmPreservesPreviousMaterial()
        {
            var key = new Key(["unknown"], 128, "00112233445566778899AABBCCDDEEFF");

            Assert.ThrowsExactly<NotSupportedException>(() => key.Generate());
            Assert.ThrowsExactly<NotSupportedException>(() => key.Generate("unknown"));
            Assert.AreEqual("00112233445566778899AABBCCDDEEFF", key.Materials.Single().Value);
        }

        [TestMethod]
        [DataRow(0u, 0u)]
        [DataRow(1u, 1u)]
        [DataRow(8u, 1u)]
        [DataRow(9u, 2u)]
        [DataRow(521u, 66u)]
        public void BitsToBytes_RoundsUp(uint bits, uint bytes)
        {
            Assert.AreEqual(bytes, KeyGeneration.BitsToBytes(bits));
        }
    }
}
