using System.Collections;
using System.ComponentModel;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class PropertyErrorsTests
    {
        private sealed class Owner : INotifyDataErrorInfo
        {
            public string Name { get; set; } = string.Empty;
            public bool HasErrors => false;
            public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged { add { } remove { } }
            public IEnumerable GetErrors(string? propertyName) => Array.Empty<object>();
        }

        [TestMethod]
        public void AddRemoveAndClear_TrackDistinctErrorsAndNotifyOwner()
        {
            var notifications = new List<string?>();
            var errors = new PropertyErrors(new Owner(), e => notifications.Add(e.PropertyName));
            errors.Add(nameof(Owner.Name), "required");
            errors.Add(nameof(Owner.Name), "too long");
            errors.Add(nameof(Owner.Name), "required");

            Assert.IsTrue(errors.HasErrors);
            CollectionAssert.AreEqual(new[] { "required", "too long" }, errors.GetErrors(nameof(Owner.Name)).Cast<string>().ToArray());
            errors.Remove(nameof(Owner.Name), e => e.Equals("required"));
            CollectionAssert.AreEqual(new[] { "too long" }, errors.GetErrors(nameof(Owner.Name)).Cast<string>().ToArray());
            errors.Clear(nameof(Owner.Name));
            Assert.IsFalse(errors.HasErrors);
            Assert.AreEqual(0, errors.GetErrors(nameof(Owner.Name)).Cast<object>().Count());
            CollectionAssert.AreEqual(new[] { "Name", "Name", "Name", "Name" }, notifications.ToArray());
        }

        [TestMethod]
        public void RemoveLastError_ClearsStateAndRaisesNotification()
        {
            var notifications = new List<string?>();
            var errors = new PropertyErrors(new Owner(), e => notifications.Add(e.PropertyName));
            errors.Add(nameof(Owner.Name), "required");

            errors.Remove(nameof(Owner.Name), _ => true);

            Assert.IsFalse(errors.HasErrors);
            CollectionAssert.AreEqual(new[] { "Name", "Name" }, notifications.ToArray());
        }
    }
}
