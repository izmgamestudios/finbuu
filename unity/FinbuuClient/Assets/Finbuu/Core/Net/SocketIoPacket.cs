// unity/FinbuuClient/Assets/Finbuu/Core/Net/SocketIoPacket.cs
// Engine.IO v4 + Socket.IO v5 text packet codec (the protocol spoken by the socket.io 4.x server in server.js).
// Frame layout:  <engine type><socket type>[/namespace,][ack id][json]
//   engine: 0 open · 1 close · 2 ping · 3 pong · 4 message · 6 noop
//   socket: 0 connect · 1 disconnect · 2 event · 3 ack · 4 connect_error
using System;
using System.Globalization;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Finbuu.Core.Net
{
    public enum EngineType { Open = 0, Close = 1, Ping = 2, Pong = 3, Message = 4, Upgrade = 5, Noop = 6 }
    public enum SocketType { Connect = 0, Disconnect = 1, Event = 2, Ack = 3, ConnectError = 4 }

    public sealed class SocketIoPacket
    {
        public EngineType Engine;
        public SocketType Socket;
        public string Namespace = "/";
        public int? AckId;
        public JToken Data;           // JSON payload (array for events/acks, object for open/connect)
        public string Raw = "";       // payload after the engine type (for Open)

        public string EventName => Socket == SocketType.Event && Data is JArray a && a.Count > 0 ? (string)a[0] : null;
        public JToken FirstArg => Data is JArray a ? (Socket == SocketType.Event ? (a.Count > 1 ? a[1] : null) : (a.Count > 0 ? a[0] : null)) : Data;

        public static SocketIoPacket Parse(string frame)
        {
            if (string.IsNullOrEmpty(frame)) throw new FormatException("empty frame");
            var p = new SocketIoPacket { Engine = (EngineType)(frame[0] - '0') };
            if (p.Engine != EngineType.Message)
            {
                p.Raw = frame.Substring(1);
                if (p.Engine == EngineType.Open && p.Raw.Length > 0) p.Data = JToken.Parse(p.Raw);
                return p;
            }
            if (frame.Length < 2) throw new FormatException("message without socket type");
            p.Socket = (SocketType)(frame[1] - '0');
            var i = 2;
            if (i < frame.Length && frame[i] == '/')
            {
                var comma = frame.IndexOf(',', i);
                if (comma < 0) { p.Namespace = frame.Substring(i); return p; }
                p.Namespace = frame.Substring(i, comma - i);
                i = comma + 1;
            }
            var start = i;
            while (i < frame.Length && char.IsDigit(frame[i])) i++;
            if (i > start) p.AckId = int.Parse(frame.Substring(start, i - start), CultureInfo.InvariantCulture);
            if (i < frame.Length) p.Data = JToken.Parse(frame.Substring(i));
            return p;
        }

        // 42[ackId]["event",data]  —  data == null sends the event with no argument (server handlers like 'latency' take only the ack)
        public static string EncodeEvent(string evt, object data, int? ackId)
        {
            var arr = new JArray { evt };
            if (data != null) arr.Add(data as JToken ?? JToken.FromObject(data));
            var sb = new StringBuilder("42");
            if (ackId.HasValue) sb.Append(ackId.Value.ToString(CultureInfo.InvariantCulture));
            sb.Append(arr.ToString(Formatting.None));
            return sb.ToString();
        }

        public static string EncodeAck(int ackId, object data)
        {
            var arr = new JArray();
            if (data != null) arr.Add(data as JToken ?? JToken.FromObject(data));
            return "43" + ackId.ToString(CultureInfo.InvariantCulture) + arr.ToString(Formatting.None);
        }

        public const string ConnectDefaultNamespace = "40";
        public const string Pong = "3";
    }
}
