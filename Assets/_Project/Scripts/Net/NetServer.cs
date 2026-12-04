// 主機端：TCP 伺服器。玩家 0 是本機（房主），遠端從 1 開始編號。
// 所有權威邏輯都在 GameFlow + MatchSim，這裡只負責收送封包。
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Profiteer.Net
{
    public class NetServer
    {
        public const int DefaultPort = 7777;
        public const int MaxPlayers = 4;

        private TcpListener _lst;
        private Thread _acceptThread;
        private volatile bool _running;
        private readonly List<Conn> _conns = new List<Conn>();
        private readonly ConcurrentQueue<Inbound> _inbox = new ConcurrentQueue<Inbound>();
        private int _nextId = 1;

        public class Inbound
        {
            public int id;
            public string type;
            public string body;
        }

        private class Conn
        {
            public int id;
            public string name = "";
            public TcpClient tcp;
            public NetworkStream stream;
            public readonly Queue<string> outQ = new Queue<string>();
            public Thread rx, tx;
            public volatile bool alive = true;
            public bool nameKnown;
        }

        public bool Running { get { return _running; } }
        public int Port = DefaultPort;

        public bool Start(int port)
        {
            // 若預設埠被佔用（前一次執行殘留、別的程式），自動往上找一個空的
            for (int attempt = 0; attempt < 6; attempt++)
            {
                int tryPort = port + attempt;
                try
                {
                    _lst = new TcpListener(IPAddress.Any, tryPort);
                    _lst.Start();
                    Port = tryPort;
                    _running = true;
                    _acceptThread = new Thread(AcceptLoop) { IsBackground = true };
                    _acceptThread.Start();
                    Debug.Log("[Net] 伺服器啟動，port " + tryPort);
                    return true;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Net] port " + tryPort + " 不可用：" + e.Message);
                    try { if (_lst != null) _lst.Stop(); } catch { }
                }
            }
            Debug.LogError("[Net] 開房失敗：7777 起連續 6 個埠都被佔用");
            _running = false;
            return false;
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                try
                {
                    var tcp = _lst.AcceptTcpClient();
                    tcp.NoDelay = true;
                    Conn c;
                    lock (_conns)
                    {
                        if (_conns.Count + 1 >= MaxPlayers)
                        {
                            try { tcp.Close(); } catch { }
                            continue;
                        }
                        c = new Conn { id = _nextId++, tcp = tcp, stream = tcp.GetStream() };
                        _conns.Add(c);
                    }
                    c.rx = new Thread(() => Reader(c)) { IsBackground = true };
                    c.tx = new Thread(() => Writer(c)) { IsBackground = true };
                    c.rx.Start();
                    c.tx.Start();
                    _inbox.Enqueue(new Inbound { id = c.id, type = "__connected", body = "" });
                }
                catch
                {
                    if (!_running) return;
                    Thread.Sleep(50);
                }
            }
        }

        private void Reader(Conn c)
        {
            try
            {
                while (_running && c.alive)
                {
                    string json = Framing.ReadFrame(c.stream);
                    if (json == null) break;
                    var msg = Json.From<NetMsg>(json);
                    if (msg == null) continue;
                    _inbox.Enqueue(new Inbound { id = c.id, type = msg.t, body = msg.body });
                }
            }
            catch { }
            finally
            {
                c.alive = false;
                _inbox.Enqueue(new Inbound { id = c.id, type = "__disconnected", body = "" });
                try { c.tcp.Close(); } catch { }
            }
        }

        private void Writer(Conn c)
        {
            try
            {
                while (_running && c.alive)
                {
                    string json = null;
                    lock (c.outQ)
                    {
                        if (c.outQ.Count > 0) json = c.outQ.Dequeue();
                    }
                    if (json == null) { Thread.Sleep(8); continue; }
                    Framing.WriteFrame(c.stream, json);
                }
            }
            catch { c.alive = false; }
        }

        public void SetName(int id, string name)
        {
            lock (_conns)
            {
                for (int i = 0; i < _conns.Count; i++)
                    if (_conns[i].id == id) { _conns[i].name = name; _conns[i].nameKnown = true; }
            }
        }

        public List<int> ClientIds()
        {
            var list = new List<int>();
            lock (_conns) { for (int i = 0; i < _conns.Count; i++) if (_conns[i].alive) list.Add(_conns[i].id); }
            list.Sort();
            return list;
        }

        public string ClientName(int id)
        {
            lock (_conns)
            {
                for (int i = 0; i < _conns.Count; i++) if (_conns[i].id == id) return _conns[i].name;
            }
            return "?";
        }

        public void Send(int playerId, string type, string body)
        {
            string json = Json.To(new NetMsg { t = type, body = body });
            lock (_conns)
            {
                for (int i = 0; i < _conns.Count; i++)
                {
                    if (_conns[i].id != playerId || !_conns[i].alive) continue;
                    lock (_conns[i].outQ) _conns[i].outQ.Enqueue(json);
                }
            }
        }

        public void Broadcast(string type, string body)
        {
            string json = Json.To(new NetMsg { t = type, body = body });
            lock (_conns)
            {
                for (int i = 0; i < _conns.Count; i++)
                {
                    if (!_conns[i].alive) continue;
                    lock (_conns[i].outQ) _conns[i].outQ.Enqueue(json);
                }
            }
        }

        public bool TryDequeue(out Inbound msg)
        {
            return _inbox.TryDequeue(out msg);
        }

        public void Stop()
        {
            _running = false;
            try { if (_lst != null) _lst.Stop(); } catch { }
            lock (_conns)
            {
                for (int i = 0; i < _conns.Count; i++)
                {
                    _conns[i].alive = false;
                    try { _conns[i].tcp.Close(); } catch { }
                }
                _conns.Clear();
            }
        }

        /// <summary>取得本機對外 IP（給房主顯示給家人輸入）。</summary>
        public static string LocalIPv4()
        {
            try
            {
                var host = Dns.GetHostEntry(Dns.GetHostName());
                string best = null;
                for (int i = 0; i < host.AddressList.Length; i++)
                {
                    var a = host.AddressList[i];
                    if (a.AddressFamily != AddressFamily.InterNetwork) continue;
                    string s = a.ToString();
                    if (s.StartsWith("127.")) continue;
                    // 優先家用網段，避免挑到 169.254.x.x（沒有 DHCP 時的自我指派位址）
                    if (s.StartsWith("192.168.") || s.StartsWith("10.")) return s;
                    if (best == null || !s.StartsWith("169.254.")) best = s;
                }
                if (best != null) return best;
                // 再退一步：用 UDP 連出去看本機會用哪個介面
                using (var sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    sock.Connect("8.8.8.8", 65530);
                    var ep = sock.LocalEndPoint as IPEndPoint;
                    if (ep != null) return ep.Address.ToString();
                }
            }
            catch { }
            return "127.0.0.1";
        }
    }
}
