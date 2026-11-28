using Leosac.KeyManager.Library.KeyStore;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class KeyEntryIdTests
    {
        [TestMethod]
        [DataRow("42", null, 42L)]
        [DataRow("SAM - 42", "SAM", 42L)]
        [DataRow("SAM - invalid", "SAM", null)]
        [DataRow(null, null, null)]
        public void ParsedIdentifier_ReturnsPrefixAndNumericPart(string? id, string? prefix, long? number)
        {
            var identifier = new KeyEntryId(id);

            Assert.AreEqual(prefix, identifier.IdPrefix);
            Assert.AreEqual(number, identifier.NumericId);
        }

        [TestMethod]
        public void Clone_SubstitutesAttributesWithoutChangingOriginal()
        {
            var handle = new object();
            var original = new KeyEntryId("SAM-%{number}") { Label = "Key %{name}", Handle = handle };

            var clone = original.Clone(new Dictionary<string, string> { ["number"] = "12", ["name"] = "Alice" });

            Assert.AreEqual("SAM-12", clone.Id);
            Assert.AreEqual("Key Alice", clone.Label);
            Assert.AreSame(handle, clone.Handle);
            Assert.AreEqual("SAM-%{number}", original.Id);
            Assert.AreEqual("Key %{name}", original.Label);
        }

        [TestMethod]
        public void Equality_DependsOnIdAndLabelButNotHandle()
        {
            var first = new KeyEntryId("12") { Label = "Key", Handle = new object() };
            var equal = new KeyEntryId("12") { Label = "Key", Handle = new object() };
            var different = new KeyEntryId("12") { Label = "Other" };

            Assert.IsTrue(first == equal);
            Assert.AreEqual(first.GetHashCode(), equal.GetHashCode());
            Assert.IsTrue(first != different);
            Assert.IsFalse(first.Equals(null));
        }

        [TestMethod]
        public void IsConfigured_RequiresIdOrLabel()
        {
            var identifier = new KeyEntryId(null);
            Assert.IsFalse(identifier.IsConfigured());

            identifier.Label = "Key";
            Assert.IsTrue(identifier.IsConfigured());

            identifier.Label = null;
            identifier.Id = "12";
            Assert.IsTrue(identifier.IsConfigured());
        }
    }
}
