using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MQTTnet;
using MQTTnet.Diagnostics.PacketInspection;

namespace Vion.Cli.Test.TestHelpers
{
    /// <summary>
    ///     Stands in for the MQTT client under the broker: accepts every connection and records the options it was
    ///     connected with, what was published and the order of both. Never touches the network, and raises no event.
    /// </summary>
    internal sealed class RecordingMqttClient : IMqttClient
    {
        public List<string> Log { get; } = [];

        public List<MqttApplicationMessage> Published { get; } = [];

        public bool IsConnected { get; private set; }

        /// <summary>The options of the connection, null until one is opened.</summary>
        public MqttClientOptions? Options { get; private set; }

        public Task<MqttClientConnectResult> ConnectAsync(MqttClientOptions options, CancellationToken cancellationToken = default)
        {
            Options = options;
            IsConnected = true;
            Log.Add("CONNECT");
            return Task.FromResult(new MqttClientConnectResult());
        }

        public Task DisconnectAsync(MqttClientDisconnectOptions options, CancellationToken cancellationToken = default)
        {
            IsConnected = false;
            Log.Add("DISCONNECT");
            return Task.CompletedTask;
        }

        public Task<MqttClientPublishResult> PublishAsync(MqttApplicationMessage applicationMessage, CancellationToken cancellationToken = default)
        {
            Published.Add(applicationMessage);
            Log.Add($"PUBLISH {applicationMessage.Topic}");
            return Task.FromResult(new MqttClientPublishResult(null, MqttClientPublishReasonCode.Success, string.Empty, []));
        }

        public Task PingAsync(CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task SendEnhancedAuthenticationExchangeDataAsync(MqttEnhancedAuthenticationExchangeData data, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<MqttClientSubscribeResult> SubscribeAsync(MqttClientSubscribeOptions options, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<MqttClientUnsubscribeResult> UnsubscribeAsync(MqttClientUnsubscribeOptions options, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public void Dispose()
        {
        }

#pragma warning disable CS0067
        public event Func<MqttApplicationMessageReceivedEventArgs, Task>? ApplicationMessageReceivedAsync;

        public event Func<MqttClientConnectedEventArgs, Task>? ConnectedAsync;

        public event Func<MqttClientConnectingEventArgs, Task>? ConnectingAsync;

        public event Func<MqttClientDisconnectedEventArgs, Task>? DisconnectedAsync;

        public event Func<InspectMqttPacketEventArgs, Task>? InspectPacketAsync;
#pragma warning restore CS0067
    }
}