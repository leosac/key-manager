using KeePassLib;
using KeePassLib.Keys;
using KeePassLib.Security;
using KeePassLib.Serialization;
using Leosac.KeyManager.Library.KeyStore;
using Leosac.KeyManager.Library.KeyStore.KeePass;
using Leosac.KeyManager.Library.KeyStore.Memory;
using Leosac.KeyManager.Library.KeyStore.Memory.UI;
using Leosac.KeyManager.Library.Plugin;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class KeePassKeyStoreTests
    {
        private const string Password = "test-password";
        private string directory = null!;
        private string databasePath = null!;
        private MemoryKeyEntryFactory factory = null!;

        [TestInitialize]
        public void Initialize()
        {
            directory = Path.Combine(Path.GetTempPath(), "LkmKeePassTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            databasePath = Path.Combine(directory, "test.kdbx");
            var composite = new CompositeKey();
            composite.AddUserKey(new KcpPassword(Password));
            var database = new PwDatabase();
            database.New(new IOConnectionInfo { Path = databasePath }, composite);
            database.Save(null);
            database.Close();
            factory = new MemoryKeyEntryFactory();
            KeyEntryFactory.Register(factory);
        }

        [TestCleanup]
        public void Cleanup()
        {
            lock (KeyEntryFactory.RegisteredFactories)
                KeyEntryFactory.RegisteredFactories.Remove(factory);
            Directory.Delete(directory, recursive: true);
        }

        private KeePassKeyStore CreateStore(string password = Password)
        {
            return new KeePassKeyStore
            {
                Properties = new KeePassKeyStoreProperties { DBPath = databasePath, Secret = password }
            };
        }

        private static MemoryKeyEntry Entry(string id, string label, string value)
        {
            var entry = new MemoryKeyEntry { Identifier = new KeyEntryId(id) { Label = label } };
            entry.SetVariant("AES128");
            entry.Variant!.KeyContainers[0].Key.SetAggregatedValueAsString(value);
            return entry;
        }

        [TestMethod]
        public async Task Store_CloseAndReopenPreservesKeyAndLabel()
        {
            const string value = "00112233445566778899AABBCCDDEEFF";
            var store = CreateStore();
            try
            {
                await store.Open();
                await store.Create(Entry("key-1", "Main key", value));
                await store.Close(true);
                Assert.AreEqual(string.Empty, store.Properties!.Secret);
                store = CreateStore();
                await store.Open();

                Assert.IsTrue(await store.CheckKeyEntryExists(new KeyEntryId("KEY-1"), KeyEntryClass.Symmetric));
                var ids = await store.GetAll(KeyEntryClass.Symmetric);
                Assert.AreEqual(1, ids.Count);
                Assert.AreEqual("Main key", ids[0].Label);
                var entry = await store.Get(new KeyEntryId("key-1"), KeyEntryClass.Symmetric);
                Assert.IsNotNull(entry);
                Assert.AreEqual("AES128", entry.Variant!.Name);
                Assert.AreEqual(value, entry.Variant.KeyContainers.Single().Key.GetAggregatedValueAsString());
            }
            finally
            {
                await store.Close(true);
            }
        }

        [TestMethod]
        public async Task CreateUpdateAndDelete_PersistChangesAndCheckDuplicates()
        {
            var store = CreateStore();
            try
            {
                await store.Open();
                await store.Create(Entry("key-1", "First", "00112233445566778899AABBCCDDEEFF"));
                await Assert.ThrowsExactlyAsync<KeyStoreException>(() => store.Create(Entry("KEY-1", "Duplicate", "00112233445566778899AABBCCDDEEFF")));
                await store.Update(Entry("key-1", "Updated", "FFEEDDCCBBAA99887766554433221100"));
                var entry = await store.Get(new KeyEntryId("key-1"), KeyEntryClass.Symmetric);
                Assert.AreEqual("FFEEDDCCBBAA99887766554433221100", entry!.Variant!.KeyContainers.Single().Key.GetAggregatedValueAsString());
                Assert.AreEqual("Updated", (await store.GetAll()).Single().Label);

                await store.Delete(new KeyEntryId("key-1"), KeyEntryClass.Symmetric);
                Assert.IsFalse(await store.CheckKeyEntryExists(new KeyEntryId("key-1"), KeyEntryClass.Symmetric));
                await Assert.ThrowsExactlyAsync<KeyNotFoundException>(() => store.Delete(new KeyEntryId("key-1"), KeyEntryClass.Symmetric));
                await store.Delete(new KeyEntryId("key-1"), KeyEntryClass.Symmetric, true);
            }
            finally
            {
                await store.Close(true);
            }
        }

        [TestMethod]
        public async Task Store_MultipleKeyVersionsSurviveReopening()
        {
            var entry = Entry("key-1", "Versions", "00112233445566778899AABBCCDDEEFF");
            entry.Variant!.KeyContainers.Clear();
            entry.Variant.KeyContainers.Add(new KeyVersion("A", 1, new Key(["AES", "Symmetric"], 128, "00112233445566778899AABBCCDDEEFF")));
            entry.Variant.KeyContainers.Add(new KeyVersion("B", 2, new Key(["AES", "Symmetric"], 128, "FFEEDDCCBBAA99887766554433221100")));
            var store = CreateStore();
            try
            {
                await store.Open();
                await store.Create(entry);
                await store.Close(true);
                store = CreateStore();
                await store.Open();

                var restored = await store.Get(new KeyEntryId("key-1"), KeyEntryClass.Symmetric);
                Assert.IsNotNull(restored);
                var versions = restored.Variant!.KeyContainers.Cast<KeyVersion>().ToArray();
                CollectionAssert.AreEqual(new byte[] { 1, 2 }, versions.Select(v => v.Version).ToArray());
                CollectionAssert.AreEqual(new[] { "00112233445566778899AABBCCDDEEFF", "FFEEDDCCBBAA99887766554433221100" }, versions.Select(v => v.Key.GetAggregatedValueAsString()).ToArray());
            }
            finally
            {
                await store.Close(true);
            }
        }

        [TestMethod]
        public async Task Update_RemovesObsoleteVersionsAfterReopening()
        {
            var entry = Entry("key-1", "Versions", "00112233445566778899AABBCCDDEEFF");
            entry.Variant!.KeyContainers.Clear();
            entry.Variant.KeyContainers.Add(new KeyVersion("A", 1, new Key(["AES", "Symmetric"], 128, "00112233445566778899AABBCCDDEEFF")));
            entry.Variant.KeyContainers.Add(new KeyVersion("B", 2, new Key(["AES", "Symmetric"], 128, "FFEEDDCCBBAA99887766554433221100")));
            var store = CreateStore();
            try
            {
                await store.Create(entry);
                entry.Variant.KeyContainers.RemoveAt(1);
                await store.Update(entry);
                await store.Close(true);
                store = CreateStore();

                var restored = await store.Get(new KeyEntryId("key-1"), KeyEntryClass.Symmetric);
                Assert.IsNotNull(restored);
                var version = (KeyVersion)restored.Variant!.KeyContainers.Single();
                Assert.AreEqual((byte)1, version.Version);
                Assert.AreEqual("00112233445566778899AABBCCDDEEFF", version.Key.GetAggregatedValueAsString());
            }
            finally
            {
                await store.Close(true);
            }
        }

        [TestMethod]
        public async Task Open_WrongPasswordReportsFailure()
        {
            var store = CreateStore("wrong-password");
            try
            {
                var error = await Assert.ThrowsExactlyAsync<KeyStoreException>(() => store.Open());
                Assert.IsNotNull(error.InnerException);
                StringAssert.Contains(error.Message, "Failed to open KeePass");
            }
            finally
            {
                await store.Close(true);
            }
        }

        [TestMethod]
        public async Task ProfilePath_SelectsNestedGroupAndPersistsOnlyInThatGroup()
        {
            var composite = new CompositeKey();
            composite.AddUserKey(new KcpPassword(Password));
            var database = new PwDatabase();
            database.Open(new IOConnectionInfo { Path = databasePath }, composite, null);
            try
            {
                var parent = new PwGroup(true, true) { Name = "Parent" };
                var child = new PwGroup(true, true) { Name = "Production" };
                database.RootGroup.AddGroup(parent, true);
                parent.AddGroup(child, true);
                database.Save(null);
            }
            finally
            {
                database.Close();
            }

            var profileStore = CreateStore();
            ((KeePassKeyStoreProperties)profileStore.Properties!).ProfilePath = " production ";
            try
            {
                await profileStore.Open();
                await profileStore.Create(Entry("profile-key", "Profile key", "00112233445566778899AABBCCDDEEFF"));
                await profileStore.Close(true);
                var rootStore = CreateStore();
                try
                {
                    Assert.AreEqual(0, (await rootStore.GetAll()).Count);
                }
                finally
                {
                    await rootStore.Close(true);
                }
                profileStore = CreateStore();
                ((KeePassKeyStoreProperties)profileStore.Properties!).ProfilePath = "PRODUCTION";
                var ids = await profileStore.GetAll();
                Assert.AreEqual("profile-key", ids.Single().Id);
                Assert.AreEqual("00112233445566778899AABBCCDDEEFF", await profileStore.GetKeyValue(new KeyEntryId("profile-key"), KeyEntryClass.Symmetric, null, null));
            }
            finally
            {
                await profileStore.Close(true);
            }
        }

        [TestMethod]
        public async Task IncompleteAndMalformedEntries_AreFilteredOrReturnedWithoutCrashing()
        {
            var composite = new CompositeKey();
            composite.AddUserKey(new KcpPassword(Password));
            var database = new PwDatabase();
            database.Open(new IOConnectionInfo { Path = databasePath }, composite, null);
            try
            {
                var incomplete = new PwEntry(true, true);
                incomplete.Strings.Set(PwDefs.TitleField, new ProtectedString(false, "incomplete"));
                var malformed = new PwEntry(true, true);
                malformed.Strings.Set(PwDefs.TitleField, new ProtectedString(false, "malformed"));
                malformed.Strings.Set("KeyData_Leosac", new ProtectedString(true, "{invalid"));
                database.RootGroup.AddEntry(incomplete, true);
                database.RootGroup.AddEntry(malformed, true);
                database.Save(null);
            }
            finally
            {
                database.Close();
            }

            var store = CreateStore();
            try
            {
                CollectionAssert.AreEquivalent(new[] { "incomplete", "malformed" }, (await store.GetAll()).Select(i => i.Id).ToArray());
                Assert.IsNull(await store.Get(new KeyEntryId("incomplete"), KeyEntryClass.Symmetric));
                Assert.IsNull(await store.Get(new KeyEntryId("malformed"), KeyEntryClass.Symmetric));
                await store.Close(true);
                store = CreateStore();
                ((KeePassKeyStoreProperties)store.Properties!).Silent = true;
                CollectionAssert.AreEqual(new[] { "malformed" }, (await store.GetAll()).Select(i => i.Id).ToArray());
                Assert.IsFalse(await store.CheckKeyEntryExists(new KeyEntryId("incomplete"), KeyEntryClass.Symmetric));
                Assert.IsTrue(await store.CheckKeyEntryExists(new KeyEntryId("MALFORMED"), KeyEntryClass.Symmetric));
            }
            finally
            {
                await store.Close(true);
            }
        }

        [TestMethod]
        public async Task ImportedEntry_SkipsMalformedVersionAndRestoresValidVersion()
        {
            var composite = new CompositeKey();
            composite.AddUserKey(new KcpPassword(Password));
            var database = new PwDatabase();
            database.Open(new IOConnectionInfo { Path = databasePath }, composite, null);
            try
            {
                var entry = new PwEntry(true, true);
                entry.Strings.Set(PwDefs.TitleField, new ProtectedString(false, "imported"));
                entry.Strings.Set(PwDefs.PasswordField, new ProtectedString(true, "00112233445566778899AABBCCDDEEFF"));
                entry.Strings.Set("KeyData_Leosac", new ProtectedString(true, "{\"KClass\":\"Symmetric\"}"));
                entry.Strings.Set("KeyVariantName_Leosac", new ProtectedString(false, "AES128"));
                entry.Strings.Set("KeyVersion_Leosac_A", new ProtectedString(true, "{\"Name\":\"A\",\"Version\":1,\"Key\":{\"KeySize\":16,\"Tags\":[\"AES\",\"Symmetric\"],\"Materials\":[{}]}}"));
                entry.Strings.Set("KeyVersion_Leosac_B", new ProtectedString(true, "{invalid"));
                database.RootGroup.AddEntry(entry, true);
                database.Save(null);
            }
            finally
            {
                database.Close();
            }

            var store = CreateStore();
            try
            {
                var restored = await store.Get(new KeyEntryId("imported"), KeyEntryClass.Symmetric);
                Assert.IsNotNull(restored);
                Assert.AreEqual("AES128", restored.Variant!.Name);
                var version = (KeyVersion)restored.Variant.KeyContainers.Single();
                Assert.AreEqual((byte)1, version.Version);
                Assert.AreEqual(128u, version.Key.KeySize);
                Assert.AreEqual("00112233445566778899AABBCCDDEEFF", version.Key.GetAggregatedValueAsString());
                Assert.IsNull(await store.Get(new KeyEntryId("imported"), KeyEntryClass.Asymmetric));
            }
            finally
            {
                await store.Close(true);
            }
        }

        [TestMethod]
        public async Task Update_MissingEntryRespectsIgnoreIfMissing()
        {
            var store = CreateStore();
            try
            {
                var entry = Entry("missing", "Missing", "00112233445566778899AABBCCDDEEFF");
                await Assert.ThrowsExactlyAsync<KeyNotFoundException>(() => store.Update(entry, false));
                await store.Update(entry, true);
                Assert.AreEqual(0, (await store.GetAll()).Count);
            }
            finally
            {
                await store.Close(true);
            }
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task KeyFileCredentials_OpenAndPersistEntries(bool includePassword)
        {
            var keyPath = Path.Combine(directory, "keyfile.bin");
            await File.WriteAllBytesAsync(keyPath, Enumerable.Range(0, 32).Select(i => (byte)i).ToArray());
            var path = Path.Combine(directory, "keyfile-db.kdbx");
            var composite = new CompositeKey();
            if (includePassword)
                composite.AddUserKey(new KcpPassword(Password));
            composite.AddUserKey(new KcpKeyFile(keyPath));
            var database = new PwDatabase();
            database.New(new IOConnectionInfo { Path = path }, composite);
            try
            {
                database.Save(null);
            }
            finally
            {
                database.Close();
            }

            var properties = new KeePassKeyStoreProperties
            {
                DBPath = path,
                KeyPath = keyPath,
                Secret = includePassword ? Password : null,
                SelectedCredentialMode = includePassword ? CredentialMode.PasswordAndKey : CredentialMode.KeyFileOnly
            };
            var store = new KeePassKeyStore { Properties = properties };
            try
            {
                await store.Open();
                await store.Create(Entry("one", "Key", "00112233445566778899AABBCCDDEEFF"));
                await store.Close(false);
                await store.Open();
                Assert.AreEqual("00112233445566778899AABBCCDDEEFF", await store.GetKeyValue(new KeyEntryId("one"), KeyEntryClass.Symmetric, null, null));
            }
            finally
            {
                await store.Close(true);
            }
        }

        [TestMethod]
        [DataRow(CredentialMode.KeyFileOnly)]
        [DataRow(CredentialMode.PasswordAndKey)]
        public async Task Open_MissingKeyFileReportsFailure(CredentialMode mode)
        {
            var store = CreateStore();
            var properties = (KeePassKeyStoreProperties)store.Properties!;
            properties.SelectedCredentialMode = mode;
            properties.KeyPath = Path.Combine(directory, "missing.key");
            try
            {
                var error = await Assert.ThrowsExactlyAsync<KeyStoreException>(() => store.Open());
                Assert.IsInstanceOfType<InvalidOperationException>(error.InnerException);
                StringAssert.Contains(error.InnerException.Message, "key file");
            }
            finally
            {
                await store.Close(true);
            }
        }

        [TestMethod]
        [DataRow(CredentialMode.PasswordOnly, true, false)]
        [DataRow(CredentialMode.KeyFileOnly, false, true)]
        [DataRow(CredentialMode.PasswordAndKey, true, true)]
        public void CredentialMode_ReportsRequiredCredentials(CredentialMode mode, bool secret, bool keyFile)
        {
            var properties = new KeePassKeyStoreProperties { SelectedCredentialMode = mode };
            Assert.AreEqual(secret, properties.SecretIsRequired);
            Assert.AreEqual(keyFile, properties.KeyFileIsRequired);
        }
    }
}
