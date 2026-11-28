using Leosac.KeyManager.Library;
using LibLogicalAccess.Card;

namespace Leosac.KeyManager.Library.KeyStore.NXP_SAM.Tests
{
    [TestClass]
    public class SAMKeyDefinitionTests
    {
        [TestMethod]
        [DataRow("DES", 128u, 3)]
        [DataRow("TK3DES", 192u, 2)]
        [DataRow("AES128", 128u, 3)]
        [DataRow("AES192", 192u, 2)]
        [DataRow("AES256", 256u, 1)]
        [DataRow("MIFARE", 48u, 3)]
        public void SymmetricVariant_HasExpectedVersionCountAndKeySize(string name, uint size, int count)
        {
            var entry = new SAMSymmetricKeyEntry();
            entry.SetVariant(name);

            Assert.IsNotNull(entry.Variant);
            Assert.AreEqual(count, entry.Variant.KeyContainers.Count);
            Assert.IsTrue(entry.Variant.KeyContainers.All(c => c is KeyVersion && c.Key.KeySize == size));
            Assert.AreEqual(0, entry.GetAllVariants(KeyEntryClass.Asymmetric).Count);
        }

        [TestMethod]
        public void MifareVariant_SeparatesKeysFromDiversificationMetadata()
        {
            var entry = new SAMSymmetricKeyEntry();
            entry.SetVariant("MIFARE");
            var materials = entry.Variant!.KeyContainers[0].Key.Materials;

            Assert.AreEqual(6, materials.Count);
            CollectionAssert.AreEqual(new[] { "Key A", "Key A Div KeyNo", "Key A Div KeyVer", "Key B", "Key B Div KeyNo", "Key B Div KeyVer" }, materials.Select(m => m.Name).ToArray());
            CollectionAssert.AreEqual(new uint[] { 0, 8, 8, 0, 8, 8 }, materials.Select(m => m.OverrideSize).ToArray());
            Assert.IsTrue(materials.Where(m => m.OverrideSize > 0).All(m => !m.ValidatePolicies));
        }

        [TestMethod]
        public void AsymmetricVariant_ContainsNamedPemPrivateAndPublicKey()
        {
            var entry = new SAMAsymmetricKeyEntry();
            entry.SetVariant("RSA");
            var materials = entry.Variant!.KeyContainers.Single().Key.Materials;

            CollectionAssert.AreEqual(new[] { KeyMaterial.PRIVATE_KEY, KeyMaterial.PUBLIC_KEY }, materials.Select(m => m.Name).ToArray());
            Assert.IsTrue(materials.All(m => m.ValueFormat == KeyValueStringFormat.Pem));
            Assert.AreEqual(0, entry.GetAllVariants(KeyEntryClass.Symmetric).Count);
        }

        [TestMethod]
        [DataRow(SAMKeyType.SAM_KEY_DES, "DES")]
        [DataRow(SAMKeyType.SAM_KEY_AES128, "AES128")]
        [DataRow(SAMKeyType.SAM_KEY_AES192, "AES192")]
        [DataRow(SAMKeyType.SAM_KEY_AES256, "AES256")]
        [DataRow(SAMKeyType.SAM_KEY_MIFARE, "MIFARE")]
        public void GetVariantName_MapsSamKeyTypes(SAMKeyType type, string name)
        {
            Assert.AreEqual(name, SAMKeyStore.GetVariantName(type));
        }

        [TestMethod]
        [DataRow("0", KeyEntryClass.Symmetric, true)]
        [DataRow("127", KeyEntryClass.Symmetric, true)]
        [DataRow("128", KeyEntryClass.Symmetric, false)]
        [DataRow("invalid", KeyEntryClass.Symmetric, false)]
        [DataRow("RSA - 2", KeyEntryClass.Asymmetric, true)]
        [DataRow("RSA - 3", KeyEntryClass.Asymmetric, false)]
        [DataRow("ECC - 7", KeyEntryClass.Asymmetric, true)]
        [DataRow("ECC - 8", KeyEntryClass.Asymmetric, false)]
        [DataRow("unknown - 0", KeyEntryClass.Asymmetric, false)]
        public async Task CheckKeyEntryExists_RespectsHardwareSlotLimits(string id, KeyEntryClass keyClass, bool expected)
        {
            var store = new SAMKeyStore();
            Assert.AreEqual(expected, await store.CheckKeyEntryExists(new KeyEntryId(id), keyClass));
        }

        [TestMethod]
        public async Task GetAll_ListsSymmetricAndRsaSlots()
        {
            var store = new SAMKeyStore();
            var symmetric = await store.GetAll(KeyEntryClass.Symmetric);
            var asymmetric = await store.GetAll(KeyEntryClass.Asymmetric);

            Assert.AreEqual(128, symmetric.Count);
            Assert.AreEqual("0", symmetric[0].Id);
            Assert.AreEqual("127", symmetric[^1].Id);
            CollectionAssert.AreEqual(new[] { "RSA - 0", "RSA - 1", "RSA - 2" }, asymmetric.Select(id => id.Id).ToArray());
        }

        [TestMethod]
        public void UsageCounter_RespectsSamSlotLimit()
        {
            Assert.IsTrue(SAMKeyStore.CheckKeyUsageCounterExists(15));
            Assert.IsFalse(SAMKeyStore.CheckKeyUsageCounterExists(16));
        }
    }
}
