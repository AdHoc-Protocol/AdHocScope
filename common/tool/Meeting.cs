// The gateway's /v, where viewers meet: the packs of the connection DataFile, whole in every message, not framed.
// Here go the orders to the recorder and its answers, the Notes, and what one viewer shows the others ( a data file
// ending with Notes, one message ).

using AdHocScope;
using Packs = org.unirail.AdHocScope.Viewer;
using DataFile = org.unirail.AdHocScope.DataFile;

namespace org.unirail.AdHocScope.DataFile
{
    public partial class Connection
    {
        internal global::System.Collections.Generic.List<object>? Met; // the packs of a message of another viewer
    }
}

namespace AdHocScope.Files
{
    // the packs with no fields are types with no objects: these stand for them
    internal sealed record StopOrder;
    internal sealed record ListOrder;

    /// <summary>A message of another viewer: its bytes, and those of its packs a viewer answers to.</summary>
    internal sealed record Message(byte[] Bytes, List<object> Packs)
    {
        public T? First<T>() where T : class => Packs.OfType<T>().FirstOrDefault();
    }

    internal sealed class Meeting : IDisposable
    {
        readonly GatewayPipe pipe;
        readonly object sending = new();
        volatile bool closing;

        static Meeting()
        {
            // the handlers are static, as CommonFile's are
            DataFile.Actor0.Start.OnReceiveD.Signature.handlers += (p, c, _) => c.Met?.Add(p);
            DataFile.Actor0.Start.OnReceiveD.Note.handlers += (p, c, _) => c.Met?.Add(p);
            DataFile.Actor0.Start.OnReceiveD.Problem.handlers += (p, c, _) => c.Met?.Add(p);
            DataFile.Actor0.Start.OnReceiveD.Viewer_Record.handlers += (p, c, _) => c.Met?.Add(p);
            DataFile.Actor0.Start.OnReceiveD.Viewer_StopRecording.handlers += (c, _) => c.Met?.Add(new StopOrder());
            DataFile.Actor0.Start.OnReceiveD.Viewer_ListRecordings.handlers += (c, _) => c.Met?.Add(new ListOrder());
            DataFile.Actor0.Start.OnReceiveD.Viewer_Recording.handlers += (p, c, _) => c.Met?.Add(p);
            DataFile.Actor0.Start.OnReceiveD.Viewer_Recordings.handlers += (p, c, _) => c.Met?.Add(p);
        }

        /// <summary>Called on the receiving thread, a message at a time.</summary>
        public event Action<Message>? Received;
        /// <summary>The gateway is gone.</summary>
        public event Action<string>? Gone;
        public bool IsOpen { get; private set; } = true;

        public Meeting(string gateway) => pipe = new GatewayPipe(gateway, "/v");

        public void Start() => new Thread(Receive) { IsBackground = true, Name = "viewers" }.Start();

        void Receive()
        {
            try
            {
                while (true)
                {
                    var bytes = pipe.ReadMessage();
                    var packs = new List<object>();
                    try
                    {
                        var link = new DataFile.Connection { Met = packs };
                        link.External(new Offline());
                        link.receiver.Write(bytes, 0, bytes.Length);
                    }
                    catch (Exception) { continue; } // not packs: nothing to answer
                    Received?.Invoke(new Message(bytes, packs));
                }
            }
            catch (IOException e)
            {
                IsOpen = false;
                if (!closing)
                    Gone?.Invoke(e.Message);
            }
        }

        /// <summary>One message of packs of the connection DataFile to all the other viewers.</summary>
        public void Send(Action<DataWriter> write)
        {
            var message = new MemoryStream();
            write(new DataWriter(message));
            lock (sending)
            {
                try
                {
                    pipe.Write(message.GetBuffer(), (int)message.Length);
                    pipe.Flush();
                }
                catch (IOException e)
                {
                    throw new ScopeException("the gateway is gone: " + e.Message, "look whether it runs, then repeat");
                }
            }
        }

        public void Dispose()
        {
            closing = true;
            pipe.Dispose();
        }
    }
}
