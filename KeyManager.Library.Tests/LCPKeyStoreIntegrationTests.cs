using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Leosac.KeyManager.Library.KeyStore;
using Leosac.KeyManager.Library.KeyStore.LCP;

namespace Leosac.KeyManager.Library.Tests;

[TestClass]
public class LCPKeyStoreIntegrationTests
{
    private sealed class LocalLcpServer : IAsyncDisposable
    {
        private readonly HttpListener listener = new();
        private readonly CancellationTokenSource cancellation = new();
        private readonly Task serverTask;
        private readonly Dictionary<Guid, JsonObject> keys = new();

        public LocalLcpServer()
        {
            using var socket = new TcpListener(IPAddress.Loopback, 0);
            socket.Start();
            int port = ((IPEndPoint)socket.LocalEndpoint).Port;
            socket.Stop();
            Address = $"http://127.0.0.1:{port}";
            listener.Prefixes.Add(Address + "/");
            listener.Start();
            serverTask = ServeAsync();
        }

        public string Address { get; }
        public List<(string Method, string Path, string? Authorization)> Requests { get; } = new();
        public JsonObject? Authentication { get; private set; }

        private async Task ServeAsync()
        {
            while (!cancellation.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await listener.GetContextAsync().WaitAsync(cancellation.Token);
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                    break;
                }

                try
                {
                    using var reader = new StreamReader(context.Request.InputStream, context.Request.ContentEncoding);
                    string body = await reader.ReadToEndAsync();
                    string path = context.Request.Url!.AbsolutePath;
                    Requests.Add((context.Request.HttpMethod, path, context.Request.Headers["Authorization"]));
                    string response;
                    if (path == "/api/User/Authenticate")
                    {
                        Authentication = JsonNode.Parse(body, new JsonNodeOptions { PropertyNameCaseInsensitive = true })!.AsObject();
                        response = "{\"tokenValue\":\"local-test-token\"}";
                    }
                    else if (path == "/api/CredentialKey/Create")
                    {
                        var key = JsonNode.Parse(body, new JsonNodeOptions { PropertyNameCaseInsensitive = true })!.AsObject();
                        Guid id = Guid.Parse(key["id"]!.GetValue<string>());
                        keys.Add(id, key);
                        response = System.Text.Json.JsonSerializer.Serialize(id);
                    }
                    else if (path == "/api/CredentialKey/Get")
                    {
                        Guid id = Guid.Parse(context.Request.QueryString["objId"] ?? throw new InvalidOperationException($"Missing objId in {context.Request.Url}"));
                        response = keys.TryGetValue(id, out var key) ? key.ToJsonString() : "null";
                    }
                    else if (path == "/api/CredentialKey/GetAll")
                    {
                        var result = new JsonArray();
                        foreach (var (id, key) in keys)
                            result.Add(new JsonObject { ["id"] = id.ToString(), ["name"] = key["name"]!.GetValue<string>() });
                        response = result.ToJsonString();
                    }
                    else if (path == "/api/CredentialKey/Update")
                    {
                        var key = JsonNode.Parse(body, new JsonNodeOptions { PropertyNameCaseInsensitive = true })!.AsObject();
                        keys[Guid.Parse(key["id"]!.GetValue<string>())] = key;
                        response = "";
                    }
                    else if (path == "/api/CredentialKey/Delete")
                    {
                        Guid id = Guid.Parse(context.Request.QueryString["objId"] ?? throw new InvalidOperationException($"Missing objId in {context.Request.Url}"));
                        keys.Remove(id);
                        response = System.Text.Json.JsonSerializer.Serialize(id);
                    }
                    else
                    {
                        context.Response.StatusCode = 404;
                        response = "Unknown endpoint";
                    }

                    byte[] bytes = Encoding.UTF8.GetBytes(response);
                    context.Response.ContentType = "application/json";
                    context.Response.ContentLength64 = bytes.Length;
                    await context.Response.OutputStream.WriteAsync(bytes);
                    context.Response.Close();
                }
                catch
                {
                    context.Response.Abort();
                    throw;
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            cancellation.Cancel();
            listener.Close();
            try
            {
                await serverTask;
            }
            finally
            {
                cancellation.Dispose();
            }
        }
    }

    [TestMethod]
    public async Task Store_AuthenticatesAndPerformsCrudAgainstLocalApi()
    {
        await using var server = new LocalLcpServer();
        var store = new LCPKeyStore
        {
            Properties = new LCPKeyStoreProperties { ServerAddress = server.Address, Username = "test-user", Secret = "test-secret" }
        };
        var id = Guid.Parse("fd434468-b9b6-44ad-8247-3cdf483a37bf");
        var entry = new LCPKeyEntry { Identifier = new KeyEntryId(id.ToString()) { Label = "Primary" } };
        entry.SetVariant("AES128");
        var version = (KeyVersion)entry.Variant!.KeyContainers.Single();
        version.Version = 3;
        version.Key.SetAggregatedValueAsString("00112233445566778899AABBCCDDEEFF");
        entry.LCPProperties!.ScopeDiversifier = "abcd";
        try
        {
            await store.Open();
            await store.Create(entry);
            Assert.IsTrue(await store.CheckKeyEntryExists(entry.Identifier, KeyEntryClass.Symmetric));
            var identifiers = await store.GetAll(KeyEntryClass.Symmetric);
            Assert.AreEqual("Primary", identifiers.Single().Label);
            Assert.AreEqual(id.ToString(), identifiers.Single().Id);
            var retrieved = (LCPKeyEntry)(await store.Get(entry.Identifier, KeyEntryClass.Symmetric))!;
            Assert.AreEqual("00112233445566778899AABBCCDDEEFF", retrieved.Variant!.KeyContainers.Single().Key.GetAggregatedValueAsString());
            Assert.AreEqual((byte)3, ((KeyVersion)retrieved.Variant.KeyContainers.Single()).Version);
            Assert.AreEqual("abcd", retrieved.LCPProperties!.ScopeDiversifier);

            entry.Identifier.Label = "Updated";
            version.Key.SetAggregatedValueAsString("FFEEDDCCBBAA99887766554433221100");
            await store.Update(entry, false);
            var updated = await store.Get(entry.Identifier, KeyEntryClass.Symmetric);
            Assert.AreEqual("Updated", updated!.Identifier.Label);
            Assert.AreEqual("FFEEDDCCBBAA99887766554433221100", updated.Variant!.KeyContainers.Single().Key.GetAggregatedValueAsString());
            await store.Delete(entry.Identifier, KeyEntryClass.Symmetric, false);
            Assert.AreEqual(0, (await store.GetAll()).Count);
        }
        finally
        {
            await store.Close(true);
        }

        Assert.AreEqual("test-user", server.Authentication!["userName"]!.GetValue<string>());
        Assert.AreEqual("test-secret", server.Authentication["password"]!.GetValue<string>());
        Assert.IsTrue(server.Requests.Where(r => r.Path.StartsWith("/api/CredentialKey/", StringComparison.Ordinal))
            .All(r => r.Authorization == "Bearer local-test-token"));
        Assert.AreEqual(string.Empty, store.Properties!.Secret);
        await Assert.ThrowsExactlyAsync<Exception>(() => store.GetAll());
    }

    [TestMethod]
    [DataRow("Remote SAM")]
    [DataRow("Key Store Placeholder")]
    public async Task Store_RoundTripsLinkedKey(string favorite)
    {
        await using var server = new LocalLcpServer();
        var store = new LCPKeyStore { Properties = new LCPKeyStoreProperties { ServerAddress = server.Address } };
        var entry = new LCPKeyEntry { Identifier = new KeyEntryId(Guid.NewGuid().ToString()) { Label = "Linked" } };
        entry.SetVariant("AES128");
        var link = entry.Variant!.KeyContainers.Single().Key.Link;
        link.KeyStoreFavorite = favorite;
        link.KeyIdentifier = new KeyEntryId("42");
        try
        {
            await store.Open();
            await store.Create(entry);
            var restored = await store.Get(entry.Identifier, KeyEntryClass.Symmetric);
            Assert.IsNotNull(restored);
            var restoredLink = restored.Variant!.KeyContainers.Single().Key.Link;
            Assert.AreEqual(favorite, restoredLink.KeyStoreFavorite);
            Assert.AreEqual("42", restoredLink.KeyIdentifier.Id);
        }
        finally
        {
            await store.Close(true);
        }
    }

    [TestMethod]
    public async Task Store_MissingKeyIsNotDeletedOrUpdated()
    {
        await using var server = new LocalLcpServer();
        var store = new LCPKeyStore { Properties = new LCPKeyStoreProperties { ServerAddress = server.Address } };
        var entry = new LCPKeyEntry { Identifier = new KeyEntryId(Guid.NewGuid().ToString()) };
        entry.SetVariant("AES128");
        try
        {
            await store.Open();
            Assert.IsFalse(await store.CheckKeyEntryExists(entry.Identifier, KeyEntryClass.Symmetric));
            Assert.IsNull(await store.Get(entry.Identifier, KeyEntryClass.Symmetric));
            await store.Delete(entry.Identifier, KeyEntryClass.Symmetric, true);
            await Assert.ThrowsExactlyAsync<KeyStoreException>(() => store.Delete(entry.Identifier, KeyEntryClass.Symmetric, false));
            await Assert.ThrowsExactlyAsync<KeyStoreException>(() => store.Update(entry, false));
            Assert.IsFalse(server.Requests.Any(r => r.Path.EndsWith("/Delete", StringComparison.Ordinal) || r.Path.EndsWith("/Update", StringComparison.Ordinal)));
        }
        finally
        {
            await store.Close(true);
        }
    }
}
