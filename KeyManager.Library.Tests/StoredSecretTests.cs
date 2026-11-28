using Leosac.KeyManager.Library.KeyStore.File;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    [DoNotParallelize]
    public class StoredSecretTests
    {
        [TestCleanup]
        public void ResetEncryption()
        {
            EncryptJsonConverter.ChangeEncryption(StoredSecretEncryptionType.CustomKey);
            EncryptJsonConverter.ResetToDefaultMasterKey();
        }

        [TestMethod]
        public void StoredSecret_CustomKeyEncryptsAndRestoresSecret()
        {
            EncryptJsonConverter.ChangeEncryption(StoredSecretEncryptionType.CustomKey, "00112233445566778899AABBCCDDEEFF");
            var properties = new FileKeyStoreProperties { Fullpath = "test", Secret = "sensitive-value", StoreSecret = true };

            var json = JsonConvert.SerializeObject(properties);
            var serialized = JObject.Parse(json);
            Assert.IsNull(serialized["Secret"]);
            Assert.AreNotEqual("sensitive-value", serialized["StoredSecret"]!.Value<string>());
            var restored = JsonConvert.DeserializeObject<FileKeyStoreProperties>(json);
            Assert.AreEqual("sensitive-value", restored!.Secret);
            Assert.IsTrue(restored.StoreSecret);
        }

        [TestMethod]
        public void StoredSecret_WhenStorageDisabledIsNotSerialized()
        {
            var properties = new FileKeyStoreProperties { Secret = "sensitive-value", StoreSecret = false };
            var json = JsonConvert.SerializeObject(properties);
            var serialized = JObject.Parse(json);

            Assert.IsNull(serialized["Secret"]);
            Assert.AreEqual(JTokenType.Null, serialized["StoredSecret"]!.Type);
            Assert.IsFalse(json.Contains("sensitive-value", StringComparison.Ordinal));
        }

        [TestMethod]
        public void StoredSecret_NoneModeRoundTripsUnencryptedValue()
        {
            EncryptJsonConverter.ChangeEncryption(StoredSecretEncryptionType.None);
            var properties = new FileKeyStoreProperties { Secret = "sample", StoreSecret = true };
            var json = JsonConvert.SerializeObject(properties);

            Assert.AreEqual("sample", JObject.Parse(json)["StoredSecret"]!.Value<string>());
            Assert.AreEqual("sample", JsonConvert.DeserializeObject<FileKeyStoreProperties>(json)!.Secret);
        }

        [TestMethod]
        public void StoredSecret_PerMachineProtectsAndRestoresSecretOnWindows()
        {
            if (!OperatingSystem.IsWindows())
                Assert.Inconclusive("Machine-protected secrets require Windows DPAPI.");
            EncryptJsonConverter.ChangeEncryption(StoredSecretEncryptionType.PerMachine);
            var properties = new FileKeyStoreProperties { Secret = "machine-test-secret", StoreSecret = true };

            var json = JsonConvert.SerializeObject(properties);
            var stored = JObject.Parse(json)["StoredSecret"]!.Value<string>();
            Assert.IsNotNull(stored);
            Assert.AreNotEqual("machine-test-secret", stored);
            Assert.IsFalse(json.Contains("machine-test-secret", StringComparison.Ordinal));
            Assert.AreEqual("machine-test-secret", JsonConvert.DeserializeObject<FileKeyStoreProperties>(json)!.Secret);
        }
    }
}
