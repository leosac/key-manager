using Leosac.KeyManager.Library.KeyStore;
using Leosac.KeyManager.Library.KeyStore.Memory;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class MemoryKeyStoreTests
    {
        private static MemoryKeyEntry Entry(string id, string label, string value = "00112233445566778899AABBCCDDEEFF")
        {
            var entry = new MemoryKeyEntry { Identifier = new KeyEntryId(id) { Label = label } };
            entry.SetVariant("aes128");
            entry.Variant!.KeyContainers[0].Key.SetAggregatedValueAsString(value);
            return entry;
        }

        [TestMethod]
        public async Task Store_CreatesThenUpdatesExistingEntry()
        {
            var store = new MemoryKeyStore();
            await store.Store(Entry("1", "First"));
            await store.Store(Entry("1", "Updated", "FFEEDDCCBBAA99887766554433221100"));

            var identifiers = await store.GetAll();
            Assert.AreEqual(1, identifiers.Count);
            var value = await store.GetKeyValue(new KeyEntryId("1"), KeyEntryClass.Symmetric, null, null);
            Assert.AreEqual("FFEEDDCCBBAA99887766554433221100", value);
            Assert.AreEqual("Updated", identifiers[0].Label);
        }

        [TestMethod]
        public async Task Create_RejectsDuplicateIdentifierOrCaseInsensitiveLabel()
        {
            var store = new MemoryKeyStore();
            await store.Create(Entry("1", "First"));

            await Assert.ThrowsExactlyAsync<KeyStoreException>(() => store.Create(Entry("1", "Other")));
            await Assert.ThrowsExactlyAsync<KeyStoreException>(() => store.Create(Entry("2", "FIRST")));
            Assert.AreEqual(1, (await store.GetAll()).Count);
        }

        [TestMethod]
        public async Task Delete_MissingEntryOnlyAllowedWhenExplicitlyIgnored()
        {
            var store = new MemoryKeyStore();
            await Assert.ThrowsExactlyAsync<KeyStoreException>(() => store.Delete(new KeyEntryId("missing"), KeyEntryClass.Symmetric));
            await store.Delete(new KeyEntryId("missing"), KeyEntryClass.Symmetric, true);

            await store.Create(Entry("1", "First"));
            await store.Delete(new KeyEntryId("1"), KeyEntryClass.Symmetric);
            Assert.AreEqual(0, (await store.GetAll()).Count);
        }

        [TestMethod]
        public async Task Search_FiltersIdAndLabelCaseInsensitivelyAndLimitsResults()
        {
            var store = new MemoryKeyStore();
            await store.Create(Entry("KEY-1", "Alpha"));
            await store.Create(Entry("2", "key beta"));
            await store.Create(Entry("3", "Other"));

            var matches = await store.Search("KeY", 1);
            Assert.AreEqual(1, matches.Count);
            Assert.AreEqual("KEY-1", matches[0].Id);
            Assert.AreEqual(3, (await store.Search(" ")).Count);
            Assert.AreEqual(0, (await store.Search("missing")).Count);
        }

        [TestMethod]
        public async Task Generate_CreatesAKeyOfTheSelectedVariantSize()
        {
            var store = new MemoryKeyStore();
            var id = await store.Generate(new KeyEntryId("generated"), KeyEntryClass.Symmetric);

            var entry = await store.Get(id, KeyEntryClass.Symmetric);
            Assert.IsNotNull(entry);
            Assert.AreEqual("AES128", entry.Variant?.Name);
            var key = await store.GetKey(id, KeyEntryClass.Symmetric);
            Assert.IsNotNull(key);
            Assert.AreEqual(16, key.GetAggregatedValueAsBinary()!.Length);
        }

        [TestMethod]
        public async Task Store_GenerateOnlyIfMissingPreservesExistingKey()
        {
            var store = new MemoryKeyStore { Options = new StoreOptions { GenerateKeys = true } };
            await store.Create(Entry("1", "First"));
            string? message = null;
            store.UserMessageNotified += (_, text) => message = text;

            await store.Store(Entry("1", "Replacement", "FFEEDDCCBBAA99887766554433221100"));

            Assert.AreEqual("00112233445566778899AABBCCDDEEFF", await store.GetKeyValue(new KeyEntryId("1"), KeyEntryClass.Symmetric, null, null));
            StringAssert.Contains(message, "already exists");
        }

        [TestMethod]
        public async Task Store_GenerationClassFilterLeavesUnselectedKeyUnchanged()
        {
            var options = new StoreOptions { GenerateKeys = true };
            options.GenerateForKeyEntryClasses.Add(KeyEntryClass.Asymmetric);
            var store = new MemoryKeyStore { Options = options };

            await store.Store(Entry("1", "First"));

            Assert.AreEqual("00112233445566778899AABBCCDDEEFF", await store.GetKeyValue(new KeyEntryId("1"), KeyEntryClass.Symmetric, null, null));
        }

        [TestMethod]
        public async Task Publish_ResolvesIdentifierVariablesAndStoresKey()
        {
            var source = new MemoryKeyStore { Options = new StoreOptions { PublishVariable = "Site A" } };
            var target = new MemoryKeyStore();
            await source.Create(Entry("key-%{pubvar}", "Label %{hexpubvar}"));
            int count = -1;

            await source.Publish(target, null, null, KeyEntryClass.Symmetric, null, (_, _, n) => count = n);

            Assert.AreEqual(1, count);
            var stored = await target.Get(new KeyEntryId("key-Site A"), KeyEntryClass.Symmetric);
            Assert.IsNotNull(stored);
            Assert.AreEqual("Label 536974652041", stored.Identifier.Label);
            Assert.AreEqual("00112233445566778899AABBCCDDEEFF", stored.Variant!.KeyContainers[0].Key.GetAggregatedValueAsString());
        }

        [TestMethod]
        public async Task Publish_DryRunDoesNotWriteToTarget()
        {
            var source = new MemoryKeyStore { Options = new StoreOptions { DryRun = true } };
            var target = new MemoryKeyStore();
            await source.Create(Entry("1", "First"));

            await source.Publish(target, null, null, KeyEntryClass.Symmetric, null, null);

            Assert.AreEqual(0, (await target.GetAll()).Count);
        }

        [TestMethod]
        public async Task Publish_ResolvesLinkedKeyAndCleansLinkedStoreSecret()
        {
            var source = new MemoryKeyStore();
            var target = new MemoryKeyStore();
            var linked = new MemoryKeyStore { Properties = new MemoryKeyStoreProperties { Secret = "secret" } };
            await linked.Create(Entry("linked", "Linked", "FFEEDDCCBBAA99887766554433221100"));
            var entry = Entry("1", "Target");
            entry.Variant!.KeyContainers[0].Key.Link.KeyIdentifier = new KeyEntryId("linked");
            entry.Variant.KeyContainers[0].Key.Link.KeyStoreFavorite = "favorite";
            await source.Create(entry);

            await source.Publish(target, name => name == "favorite" ? linked : null, null, KeyEntryClass.Symmetric, null, null);

            Assert.AreEqual("FFEEDDCCBBAA99887766554433221100", await target.GetKeyValue(new KeyEntryId("1"), KeyEntryClass.Symmetric, null, null));
            Assert.AreEqual(string.Empty, linked.Properties.Secret);
            var stored = await target.Get(new KeyEntryId("1"), KeyEntryClass.Symmetric);
            Assert.IsFalse(stored!.Variant!.KeyContainers[0].Key.Link.KeyIdentifier.IsConfigured());
        }

        [TestMethod]
        public async Task Publish_MissingLinkedStoreCallbackFailsAndCleansTargetSecret()
        {
            var source = new MemoryKeyStore();
            var target = new MemoryKeyStore { Properties = new MemoryKeyStoreProperties { Secret = "secret" } };
            var entry = Entry("1", "Target");
            entry.Variant!.KeyContainers[0].Key.Link.KeyIdentifier = new KeyEntryId("linked");
            entry.Variant.KeyContainers[0].Key.Link.KeyStoreFavorite = "favorite";
            await source.Create(entry);

            await Assert.ThrowsExactlyAsync<KeyStoreException>(() => source.Publish(target, null, null, KeyEntryClass.Symmetric, null, null));

            Assert.AreEqual(string.Empty, target.Properties.Secret);
            Assert.AreEqual(0, (await target.GetAll()).Count);
        }

        [TestMethod]
        public async Task Diff_ReportsMissingAndChangedKeys()
        {
            var source = new MemoryKeyStore();
            var target = new MemoryKeyStore();
            await source.Create(Entry("1", "First"));
            await source.Create(Entry("2", "Second"));
            await target.Create(Entry("1", "First", "FFEEDDCCBBAA99887766554433221100"));

            var error = await Assert.ThrowsExactlyAsync<KeyStoreException>(() => source.Diff(target, _ => null, null, KeyEntryClass.Symmetric, null, null));

            StringAssert.Contains(error.Message, "Missing: 1 - Differences: 1");
            StringAssert.Contains(error.Message, "doesn't match");
            StringAssert.Contains(error.Message, "is missing");
        }

        [TestMethod]
        public void DefaultEntry_ReturnsIndependentDeepCopy()
        {
            var store = new MemoryKeyStore();
            var entry = Entry("1", "Original");
            store.DefaultKeyEntries[KeyEntryClass.Symmetric] = entry;

            var copy = store.GetDefaultKeyEntry(KeyEntryClass.Symmetric);
            Assert.IsNotNull(copy);
            copy.Identifier.Label = "Modified";
            copy.Variant!.KeyContainers[0].Key.SetAggregatedValueAsString("FFEEDDCCBBAA99887766554433221100");

            Assert.AreEqual("Original", entry.Identifier.Label);
            Assert.AreEqual("00112233445566778899AABBCCDDEEFF", entry.Variant!.KeyContainers[0].Key.GetAggregatedValueAsString());
            Assert.AreSame(entry, store.GetDefaultKeyEntry(KeyEntryClass.Symmetric, false));
        }

        [TestMethod]
        [DataRow(false, "")]
        [DataRow(true, "secret")]
        public async Task Close_CleansOnlyNonPersistentSecrets(bool storeSecret, string expected)
        {
            var properties = new MemoryKeyStoreProperties { Secret = "secret", StoreSecret = storeSecret };
            var store = new MemoryKeyStore { Properties = properties };

            await store.Close(true);

            Assert.AreEqual(expected, properties.Secret);
        }

        [TestMethod]
        public async Task MoveEntries_ReordersWithoutMovingPastBounds()
        {
            var store = new MemoryKeyStore();
            await store.Create(Entry("1", "First"));
            await store.Create(Entry("2", "Second"));
            await store.Create(Entry("3", "Third"));

            await store.MoveDown(new KeyEntryId("2"), KeyEntryClass.Symmetric);
            CollectionAssert.AreEqual(new[] { "2", "1", "3" }, (await store.GetAll()).Select(id => id.Id).ToArray());
            await store.MoveDown(new KeyEntryId("2"), KeyEntryClass.Symmetric);
            await store.MoveUp(new KeyEntryId("3"), KeyEntryClass.Symmetric);
            CollectionAssert.AreEqual(new[] { "2", "1", "3" }, (await store.GetAll()).Select(id => id.Id).ToArray());
            await store.MoveUp(new KeyEntryId("2"), KeyEntryClass.Symmetric);
            CollectionAssert.AreEqual(new[] { "1", "2", "3" }, (await store.GetAll()).Select(id => id.Id).ToArray());
        }
    }
}
