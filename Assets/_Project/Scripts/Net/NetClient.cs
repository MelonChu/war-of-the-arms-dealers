// 客機端：連到房主，送指令、收快照。
using System;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;

namespace Profiteer.Net
{
    public class NetClient
    {
        private TcpClient _tcp;
        private NetworkStream _stream;
        private Thread _rx, _tx;
        private volatile bool _running;
        private readonly ConcurrentQueue<NetMsg> _inbox = new ConcurrentQueue<NetMsg>();
        private readonly ConcurrentQueue<string> _outQ = new ConcurrentQueue<string>();

        public volatile bool Connected;
        public volatile bool Failed;
        public string LastError = "";

        public void ConnectAsync(string ip, int port, string playerName)
        {
            Failed = false;
            Connected = false;
            _running = true;
            var t = new Thread(() =>
            {
                try
                {
                    _tcp = new TcpClient();
                    _tcp.NoDelay = true;
                    var ar = _tcp.BeginConnect(ip, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(4000))
                    {
                        Failed = true;
                        LastError = "timeout";
                        try { _tcp.Close(); } catch { }
                        return;
                    }
                    _tcp.EndConnect(ar);
                    _stream = _tcp.GetStream();
                    Connected = true;
                    Send("hello", playerName);
                    _rx = new Thread(Reader) { IsBackground = true };
                    _tx = new Thread(Writer) { IsBackground = true };
                    _rx.Start();
                    _tx.Start();
                }
                catch (Exception e)
                {
                    Failed = true;
                    LastError = e.Message;
                    Connected = false;
                }
            }) { IsBackground = true };
            t.Start();
        }

        private void Reader()
        {
            try
            {
                while (_running)
                {
                    string json = Framing.ReadFrame(_stream);
                    if (json == null) break;
                    var msg = Json.From<NetMsg>(json);
                    if (msg != null) _inbox.Enqueue(msg);
                }
            }
            catch { }
            finally
            {
                Connected = false;
                _running = false;
            }
        }

        private void Writer()
        {
            try
            {
                while (_running)
                {
                    string json;
                    if (!_outQ.TryDequeue(out json)) { Thread.Sleep(8); continue; }
                    Framing.WriteFrame(_stream, json);
                }
            }
            catch { Connected = false; }
        }

        public void Send(string type, string body)
        {
            if (!Connected) return;
            _outQ.Enqueue(Json.To(new NetMsg { t = type, body = body }));
        }

        public bool TryRead(out NetMsg msg)
        {
            return _inbox.TryDequeue(out msg);
        }

        public void Stop()
        {
            _running = false;
            Connected = false;
            try { if (_tcp != null) _tcp.Close(); } catch { }
        }
    }
}
