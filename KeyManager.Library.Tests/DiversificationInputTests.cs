using Leosac.KeyManager.Library.DivInput;
using Leosac.KeyManager.Library.KeyStore;
using Leosac.KeyManager.Library.KeyStore.Memory;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class DiversificationInputTests
    {
        [TestMethod]
        public void Compute_CombinesIdentifierVersionAndStoreAttribute()
        {
            var store = new MemoryKeyStore();
            store.Attributes["site"] = "AABB";
            var context = new DivInputContext
            {
                KeyStore = store,
                KeyEntry = new MemoryKeyEntry { Identifier = new KeyEntryId("A1") },
                KeyContainer = new KeyVersion("Key", 10)
            };
            DivInputFragment[] fragments = [new KeyEntryIdDivInputFragment(), new KeyVersionDivInputFragment(), new KeyStoreAttributeDivInputFragment { Attribute = "SITE" }];

            var value = KeyStore.KeyStore.ComputeDivInput(context, fragments);

            Assert.AreEqual("41310AAABB", value);
            Assert.AreEqual(value, context.CurrentDivInput);
        }

        [TestMethod]
        public void Compute_NoFragmentsClearsPreviousInput()
        {
            var context = new DivInputContext { CurrentDivInput = "OLD" };

            Assert.IsNull(KeyStore.KeyStore.ComputeDivInput(context, []));
            Assert.IsNull(context.CurrentDivInput);
        }

        [TestMethod]
        public void StoreAttribute_UsesAdditionalAttributesWhenStoreDoesNotContainKey()
        {
            var context = new DivInputContext { AdditionalKeyStoreAttributes = new Dictionary<string, string> { ["site"] = "1234" } };
            var fragment = new KeyStoreAttributeDivInputFragment { Attribute = "SITE" };

            Assert.AreEqual("1234", fragment.GetFragment(context));
        }

        [TestMethod]
        public void IdentifierFragment_RequiresAnIdentifier()
        {
            var fragment = new KeyEntryIdDivInputFragment();
            var error = Assert.ThrowsExactly<Exception>(() => fragment.GetFragment(new DivInputContext()));
            StringAssert.Contains(error.Message, "Missing Key Entry");
        }

        [TestMethod]
        public void StaticAndRandomFragments_ComposeValidHexAndCloneConfiguration()
        {
            var fixedFragment = new StaticDivInputFragment { Input = "AABB" };
            var randomFragment = new RandomDivInputFragment { ByteLength = 8 };
            var clonedFixed = (StaticDivInputFragment)fixedFragment.Clone();
            var clonedRandom = (RandomDivInputFragment)randomFragment.Clone();
            fixedFragment.Input = "FFFF";
            randomFragment.ByteLength = 1;
            var context = new DivInputContext();

            var result = KeyStore.KeyStore.ComputeDivInput(context, [clonedFixed, clonedRandom]);

            Assert.IsNotNull(result);
            StringAssert.StartsWith(result, "AABB");
            Assert.AreEqual(20, result.Length);
            Assert.AreEqual(10, Convert.FromHexString(result).Length);
            Assert.AreEqual(result, context.CurrentDivInput);
        }

        [TestMethod]
        [DataRow("", 4, (byte)0, "00000000")]
        [DataRow("AABB", 4, (byte)0, "AABB0000")]
        [DataRow("AABB", 4, (byte)0x80, "AABB8080")]
        [DataRow("AABB", 2, (byte)0x80, "AABB")]
        [DataRow("AABBCC", 2, (byte)0x80, "AABBCC")]
        [DataRow("AABB", 0, (byte)0x80, "AABB")]
        public void Padding_FillsToTargetByteLengthWithoutTruncating(string prefix, int targetLength, byte paddingByte, string expected)
        {
            var context = new DivInputContext();
            var padding = new PaddingDivInputFragment { PadLength = targetLength, PadByte = paddingByte };

            var result = KeyStore.KeyStore.ComputeDivInput(context, [new StaticDivInputFragment { Input = prefix }, padding]);

            Assert.AreEqual(expected, result);
            Assert.AreEqual(expected, context.CurrentDivInput);
        }

        [TestMethod]
        public void Padding_MultipleFragmentsSeeTheEntirePreviousInput()
        {
            var context = new DivInputContext();
            var result = KeyStore.KeyStore.ComputeDivInput(context,
            [
                new StaticDivInputFragment { Input = "AA" },
                new PaddingDivInputFragment { PadLength = 2, PadByte = 0 },
                new StaticDivInputFragment { Input = "BB" },
                new PaddingDivInputFragment { PadLength = 5, PadByte = 0xFF }
            ]);

            Assert.AreEqual("AA00BBFFFF", result);
            Assert.AreEqual(result, context.CurrentDivInput);
        }

        [TestMethod]
        [DataRow("A")]
        [DataRow("GG")]
        public void Padding_RejectsInvalidHexadecimalInput(string prefix)
        {
            var context = new DivInputContext();
            Assert.ThrowsExactly<FormatException>(() => KeyStore.KeyStore.ComputeDivInput(context,
                [new StaticDivInputFragment { Input = prefix }, new PaddingDivInputFragment { PadLength = 1 }]));
        }

        [TestMethod]
        public void Padding_RejectsNegativeTargetLength()
        {
            var padding = new PaddingDivInputFragment { PadLength = -1 };
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => padding.GetFragment(new DivInputContext()));
        }

        [TestMethod]
        public void StoreAttribute_PrefersStoreAndReportsMissingAttribute()
        {
            var store = new MemoryKeyStore();
            store.Attributes["site"] = "AABB";
            var context = new DivInputContext { KeyStore = store, AdditionalKeyStoreAttributes = new Dictionary<string, string> { ["site"] = "CCDD" } };
            var fragment = new KeyStoreAttributeDivInputFragment { Attribute = "SITE" };

            Assert.AreEqual("AABB", fragment.GetFragment(context));
            fragment.Attribute = "missing";
            var error = Assert.ThrowsExactly<Exception>(() => fragment.GetFragment(context));
            StringAssert.Contains(error.Message, "Missing Key Store attribute");
        }
    }
}
