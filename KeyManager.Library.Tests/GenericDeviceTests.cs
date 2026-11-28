using Leosac.KeyManager.Library.Common;
using Leosac.KeyManager.Library.KeyStore.Memory;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class GenericDeviceTests
    {
        [TestMethod]
        public async Task GenericDevice_RequiresNoReaderAndPreservesStoreIdentity()
        {
            var store = new MemoryKeyStore();
            store.Attributes["uid"] = "ABCD";
            using var device = new GenericCardDevice(store);
            using var pause = new ManualResetEventSlim(true);
            var messages = new List<string>();

            await device.InitializeReaderAsync((message, _) => messages.Add(message), null);
            var inserted = await device.WaitForCardInsertionAsync(TimeSpan.Zero, true, CancellationToken.None, pause, log: (message, _) => messages.Add(message));
            var prepared = await device.PrepareForBatchAsync(CancellationToken.None);
            await device.EnsureCardInserted();
            await device.WaitForRemovalAsync(CancellationToken.None);
            await device.DisconnectAsync(CancellationToken.None);

            Assert.AreEqual("Memory", device.DeviceName);
            Assert.AreEqual("ABCD", device.DeviceUid);
            Assert.IsFalse(device.IsSAMDevice);
            Assert.IsNull(device.GetReader());
            Assert.IsTrue(inserted);
            Assert.IsTrue(prepared);
            Assert.AreEqual(2, messages.Count);
            StringAssert.Contains(messages[1], "no device insertion required");
        }

        [TestMethod]
        public void GenericDevice_CancelledOperationsThrow()
        {
            using var device = new GenericCardDevice(new MemoryKeyStore());
            using var pause = new ManualResetEventSlim(true);
            using var source = new CancellationTokenSource();
            source.Cancel();

            Assert.ThrowsExactly<OperationCanceledException>(() => device.WaitForCardInsertionAsync(TimeSpan.Zero, true, source.Token, pause));
            Assert.ThrowsExactly<OperationCanceledException>(() => device.PrepareForBatchAsync(source.Token));
            Assert.ThrowsExactly<OperationCanceledException>(() => device.WaitForRemovalAsync(source.Token));
            Assert.ThrowsExactly<OperationCanceledException>(() => device.DisconnectAsync(source.Token));
            Assert.ThrowsExactly<OperationCanceledException>(() => device.EnsureCardInserted(source.Token));
        }
    }
}
