using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MQTTnet.Protocol;
using Vion.Cli.Bus;
using Vion.Cli.Test.TestHelpers;

namespace Vion.Cli.Test.Bus
{
    /// <summary>
    ///     The broker client's own refusals, which happen before it opens a connection, and the last will it hands to
    ///     the MQTT client, at connect and on the way out. What the MQTT client then sends is behind the network and is
    ///     proven live.
    /// </summary>
    [TestClass]
    public class MqttBrokerShould
    {
        [TestMethod]
        [TestProperty("spec", "AC-WATCH-002.9")]
        [DataRow("ws://broker.example.test/ws", "the scheme ws")]
        [DataRow("https://broker.example.test/ws", "the scheme https")]
        [DataRow("wss://user:secret@broker.example.test/ws", "the scheme wss")]
        public async Task RefuseAddressThatIsNotWssOrCarriesCredentials(string address, string named)
        {
            // Arrange
            var client = new RecordingMqttClient();
            var broker = new MqttBroker(() => client);
            var session = new BrokerSession(new Uri(address),
                                            "sub_abc123_",
                                            5,
                                            0,
                                            "will/topic",
                                            1);

            // Act / Assert
            var exception = await Assert.ThrowsExactlyAsync<BrokerRefusedException>(() => broker.ConnectAsync(session, "test-token", CancellationToken.None));
            StringAssert.Contains(exception.Message, named);
            Assert.DoesNotContain("secret", exception.Message);
            Assert.IsNull(client.Options);
        }

        [TestMethod]
        [TestProperty("spec", "AC-WATCH-002.2")]
        public async Task RegisterWillWithCorrelationIdOnConnect()
        {
            // Arrange
            var client = new RecordingMqttClient();
            var broker = new MqttBroker(() => client);

            // Act
            await using var connection = await broker.ConnectAsync(SessionAt(5), "test-token", CancellationToken.None);

            // Assert
            Assert.IsNotNull(client.Options);
            Assert.AreEqual("will/topic", client.Options.WillTopic);
            Assert.AreEqual(MqttQualityOfServiceLevel.AtLeastOnce, client.Options.WillQualityOfServiceLevel);
            AssertIsCorrelationId(client.Options.WillCorrelationData);
        }

        [TestMethod]
        [TestProperty("spec", "AC-WATCH-002.8")]
        public async Task PublishEmptyWillWithCorrelationIdBeforeDisconnecting()
        {
            // Arrange
            var client = new RecordingMqttClient();
            var broker = new MqttBroker(() => client);
            await using var connection = await broker.ConnectAsync(SessionAt(5), "test-token", CancellationToken.None);

            // Act
            await connection.EndAsync(CancellationToken.None);

            // Assert
            CollectionAssert.AreEqual(new[] { "CONNECT", "PUBLISH will/topic", "DISCONNECT" }, client.Log);
            Assert.IsTrue(client.Published[0].Payload.IsEmpty);
            Assert.AreEqual(MqttQualityOfServiceLevel.AtLeastOnce, client.Published[0].QualityOfServiceLevel);
            AssertIsCorrelationId(client.Published[0].CorrelationData);
        }

        [TestMethod]
        [TestProperty("spec", "AC-WATCH-002.2")]
        public async Task RegisterWillWithoutCorrelationIdWhereProtocolHasNone()
        {
            // Arrange
            var client = new RecordingMqttClient();
            var broker = new MqttBroker(() => client);

            // Act
            await using var connection = await broker.ConnectAsync(SessionAt(4), "test-token", CancellationToken.None);

            // Assert
            Assert.IsNotNull(client.Options);
            Assert.AreEqual("will/topic", client.Options.WillTopic);
            Assert.IsNull(client.Options.WillCorrelationData);
        }

        [TestMethod]
        [TestProperty("spec", "AC-WATCH-002.8")]
        public async Task PublishWillWithoutCorrelationIdWhereProtocolHasNone()
        {
            // Arrange
            var client = new RecordingMqttClient();
            var broker = new MqttBroker(() => client);
            await using var connection = await broker.ConnectAsync(SessionAt(4), "test-token", CancellationToken.None);

            // Act
            await connection.EndAsync(CancellationToken.None);

            // Assert
            CollectionAssert.AreEqual(new[] { "CONNECT", "PUBLISH will/topic", "DISCONNECT" }, client.Log);
            Assert.IsNull(client.Published[0].CorrelationData);
        }

        private static BrokerSession SessionAt(int protocolVersion)
        {
            return new BrokerSession(new Uri("wss://broker.example.test/ws"),
                                     "sub_abc123_",
                                     protocolVersion,
                                     0,
                                     "will/topic",
                                     1);
        }

        private static void AssertIsCorrelationId(byte[]? correlationData)
        {
            Assert.IsNotNull(correlationData);
            Assert.IsTrue(Guid.TryParseExact(Encoding.UTF8.GetString(correlationData), "D", out var correlationId));
            Assert.AreNotEqual(Guid.Empty, correlationId);
        }
    }
}