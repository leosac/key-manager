using Leosac.KeyManager.Library.KeyStore;
using Leosac.KeyManager.Library.KeyStore.LCP;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class LCPKeyStoreTests
    {
        [TestMethod]
        [DataRow("AES128", "AES", 128u)]
        [DataRow("aes256", "AES", 256u)]
        [DataRow("2K3DES", "DES", 128u)]
        [DataRow("3k3des", "DES", 192u)]
        [DataRow("rsa-public", "RSA", 0u)]
        [DataRow("rsa-private", "RSA", 0u)]
        [DataRow("HMAC", "hmac", 0u)]
        public void CreateVariantFromKeyType_MapsAlgorithmAndSize(string keyType, string expectedAlgorithm, uint expectedSize)
        {
            var entry = new LCPKeyEntry();
            var variant = entry.CreateVariantFromKeyType(keyType);

            Assert.IsNotNull(variant);
            Assert.AreEqual(expectedAlgorithm, variant.Name);
            var key = variant.KeyContainers.Single().Key;
            Assert.AreEqual(expectedSize, key.KeySize);
            CollectionAssert.Contains(key.Tags.ToArray(), expectedAlgorithm);
        }

        [TestMethod]
        [DataRow("DES", "2k3des")]
        [DataRow("TK3DES", "3k3des")]
        [DataRow("AES128", "aes128")]
        [DataRow("HMAC", "hmac")]
        public void GetKeyTypeFromVariant_MapsAlgorithmsToServerNames(string name, string expected)
        {
            Assert.AreEqual(expected, LCPKeyEntry.GetKeyTypeFromVariant(new KeyEntryVariant { Name = name }));
        }

        [TestMethod]
        public void CreateCredentialKey_MapsValueVersionScopeAndDatabaseStorage()
        {
            var id = Guid.Parse("fd434468-b9b6-44ad-8247-3cdf483a37bf");
            var entry = new LCPKeyEntry();
            entry.SetVariant("AES128");
            var version = (KeyVersion)entry.Variant!.KeyContainers.Single();
            version.Version = 3;
            version.Key.SetAggregatedValueAsString("00112233445566778899AABBCCDDEEFF");
            entry.LCPProperties!.ScopeDiversifier = "abcd";

            var result = LCPKeyStore.CreateCredentialKey(new KeyEntryId(id.ToString()) { Label = "Primary" }, entry.Variant, entry.LCPProperties);

            Assert.AreEqual(id, result.Id);
            Assert.AreEqual("Primary", result.Name);
            Assert.AreEqual("aes128", result.KeyType);
            Assert.AreEqual("00112233445566778899AABBCCDDEEFF", result.Value);
            Assert.AreEqual((byte)3, result.Version);
            Assert.AreEqual("database", result.KeyStoreType);
            Assert.AreEqual("abcd", result.ScopeDiversifier);
            Assert.AreEqual(entry.LCPProperties.Scope, result.Scope);
        }

        [TestMethod]
        [DataRow("Remote SAM", "Remote SAM")]
        [DataRow("Key Store Placeholder", null)]
        public void CreateCredentialKey_MapsReferencedKeyStore(string favorite, string? expectedStore)
        {
            var entry = new LCPKeyEntry();
            entry.SetVariant("AES128");
            var link = entry.Variant!.KeyContainers.Single().Key.Link;
            link.KeyStoreFavorite = favorite;
            link.KeyIdentifier.Id = "42";

            var result = LCPKeyStore.CreateCredentialKey(new KeyEntryId(null), entry.Variant, null);

            Assert.AreEqual("sam", result.KeyStoreType);
            Assert.AreEqual(expectedStore, result.KeyStore);
            Assert.AreEqual("42", result.KeyStoreReference);
            Assert.AreEqual("New Key", result.Name);
        }

        [TestMethod]
        public async Task StoreOperations_RequireAuthentication()
        {
            var store = new LCPKeyStore();
            var id = new KeyEntryId(Guid.NewGuid().ToString());
            var error = await Assert.ThrowsExactlyAsync<Exception>(() => store.CheckKeyEntryExists(id, KeyEntryClass.Symmetric));
            StringAssert.Contains(error.Message, "open the key store");
            await Assert.ThrowsExactlyAsync<Exception>(() => store.GetAll());
        }
    }
}
