using Leosac.KeyManager.Library.Policy;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class KeyValidationTests
    {
        [TestMethod]
        [DataRow("0", "Key is not correctly formated to be parsed to a byte array.")]
        [DataRow("0011", "Wrong key length.")]
        public void KeyLengthPolicy_RejectsInvalidLengthsWithoutChangingMaterial(string value, string expectedMessage)
        {
            var key = new Key(null, 32, "AABBCCDD");

            var error = Assert.ThrowsExactly<KeyPolicyException>(() => key.Materials[0].Value = value);

            Assert.AreEqual(expectedMessage, error.Message);
            Assert.AreEqual("AABBCCDD", key.Materials[0].Value);
        }

        [TestMethod]
        public void HexadecimalPolicy_RejectsInvalidMaterialWithoutChangingIt()
        {
            var key = new Key(null, 0, "AABB");
            key.Policies.Add(new HexadecimalPolicy());

            Assert.ThrowsExactly<FormatException>(() => key.Materials[0].Value = "XYZ1");
            Assert.AreEqual("AABB", key.Materials[0].Value);
            key.Materials[0].Value = "0011";
            Assert.AreEqual("0011", key.Materials[0].Value);
        }

        [TestMethod]
        [DataRow("-----BEGIN PUBLIC KEY-----\nAQID\n-----END PRIVATE KEY-----")]
        [DataRow("-----BEGIN KEY-----\nAQID")]
        [DataRow("-----BEGIN KEY-----\n!!!!\n-----END KEY-----")]
        public void ConvertPem_RejectsMalformedBlocks(string pem)
        {
            Assert.ThrowsExactly<FormatException>(() => KeyMaterial.ConvertValueFormat(pem, KeyValueStringFormat.HexString, KeyValueStringFormat.Pem));
        }

        [TestMethod]
        public void AggregatedBinary_PadsEachMaterialToItsOwnConfiguredSize()
        {
            var key = new Key(null, 32, new KeyMaterial("AABB"), new KeyMaterial("CC", null, 16));

            Assert.AreEqual("AABBCC", Convert.ToHexString(key.GetAggregatedValueAsBinary(false)!));
            Assert.AreEqual("AABB0000CC00", Convert.ToHexString(key.GetAggregatedValueAsBinary(true)!));
        }

        [TestMethod]
        [DataRow("AES", 16u, 128u)]
        [DataRow("des", 24u, 192u)]
        [DataRow("RSA", 16u, 16u)]
        [DataRow("AES", 128u, 128u)]
        public void Deserialize_LegacySymmetricKeySizesAreConvertedFromBytes(string algorithm, uint storedSize, uint expectedSize)
        {
            var json = Newtonsoft.Json.JsonConvert.SerializeObject(new { Tags = new[] { algorithm }, KeySize = storedSize });

            var key = Newtonsoft.Json.JsonConvert.DeserializeObject<Key>(json);

            Assert.IsNotNull(key);
            Assert.AreEqual(expectedSize, key.KeySize);
            Assert.AreEqual((expectedSize + 7) / 8, key.KeySizeInBytes);
        }

        [TestMethod]
        public void SetAggregatedValue_SplitsValuesUsingMaterialOverrides()
        {
            var auxiliaryMaterial = new KeyMaterial("", null, 16) { ValidatePolicies = false };
            var key = new Key(null, 32, new KeyMaterial(), auxiliaryMaterial);

            key.SetAggregatedValueAsString("AABBCCDD1122");

            Assert.AreEqual("AABBCCDD", key.Materials[0].Value);
            Assert.AreEqual("1122", key.Materials[1].Value);
            Assert.AreEqual("AABBCCDD1122", key.GetAggregatedValueAsString());
        }
    }
}
