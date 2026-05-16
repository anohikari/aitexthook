using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using AITextHook.Frequency;

namespace AITextHook.Web;

/// <summary>
/// Lightweight embedded HTTP + WebSocket server that serves a live OCR output page.
/// </summary>
public sealed class OcrWebServer : IDisposable
{
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;
    private readonly ConcurrentDictionary<WebSocket, byte> _clients = new();
    private readonly int _maxHistory;
    private JpdbFrequencyData? _freqData;

    public OcrWebServer(int maxHistory = 50)
    {
        _maxHistory = maxHistory;
    }

    /// <summary>Attach a loaded frequency dataset so the /freq endpoint works.</summary>
    public void SetFrequencyData(JpdbFrequencyData data) => _freqData = data;

    // ── Lifecycle ────────────────────────────────────────────────────────────

    public void Start(int port = 5000)
    {
        if (_listener is { IsListening: true }) return;

        _cts = new CancellationTokenSource();
        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://localhost:{port}/");
        _listener.Start();

        _acceptTask = AcceptLoopAsync(_cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        try { _listener?.Stop(); } catch { /* ignore */ }
    }

    public void Dispose() => Stop();

    // ── Broadcast ────────────────────────────────────────────────────────────

    public void Broadcast(string text)
    {
        if (_clients.IsEmpty) return;

        var payload = JsonSerializer.Serialize(new
        {
            text,
            time = DateTime.Now.ToString("HH:mm:ss")
        });

        byte[] bytes = Encoding.UTF8.GetBytes(payload);
        var segment = new ArraySegment<byte>(bytes);

        foreach (var (ws, _) in _clients)
        {
            _ = SendSafeAsync(ws, segment);
        }
    }

    private async Task SendSafeAsync(WebSocket ws, ArraySegment<byte> segment)
    {
        try
        {
            if (ws.State == WebSocketState.Open)
                await ws.SendAsync(segment, WebSocketMessageType.Text, true, CancellationToken.None);
        }
        catch
        {
            _clients.TryRemove(ws, out _);
        }
    }

    // ── Accept loop ──────────────────────────────────────────────────────────

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener is { IsListening: true })
        {
            try
            {
                var context = await _listener.GetContextAsync();
                _ = HandleRequestAsync(context, ct);
            }
            catch (HttpListenerException) when (ct.IsCancellationRequested) { break; }
            catch (ObjectDisposedException) { break; }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[OcrWebServer] Accept error: {ex.Message}");
            }
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext context, CancellationToken ct)
    {
        var req = context.Request;
        var resp = context.Response;

        // WebSocket upgrade request
        if (req.IsWebSocketRequest)
        {
            var wsContext = await context.AcceptWebSocketAsync(null);
            var ws = wsContext.WebSocket;
            _clients.TryAdd(ws, 0);
            await DrainWebSocketAsync(ws, ct);
            _clients.TryRemove(ws, out _);
            return;
        }

        // Serve the HTML page for GET /
        if (req.HttpMethod == "GET" && (req.Url?.AbsolutePath == "/" || req.Url?.AbsolutePath == ""))
        {
            byte[] body = Encoding.UTF8.GetBytes(BuildPage());
            resp.ContentType = "text/html; charset=utf-8";
            resp.ContentLength64 = body.Length;
            await resp.OutputStream.WriteAsync(body, ct);
            resp.Close();
            return;
        }

        // Frequency lookup: GET /freq?word=<url-encoded-word>
        if (req.HttpMethod == "GET" && req.Url?.AbsolutePath == "/freq")
        {
            resp.Headers.Add("Access-Control-Allow-Origin", "*");
            string word = req.QueryString["word"] ?? string.Empty;
            int? rank = _freqData?.GetRank(word);
            var result = rank.HasValue
                ? JsonSerializer.Serialize(new { word, rank = rank.Value, found = true })
                : JsonSerializer.Serialize(new { word, rank = (int?)null, found = false });
            byte[] freqBody = Encoding.UTF8.GetBytes(result);
            resp.ContentType = "application/json; charset=utf-8";
            resp.ContentLength64 = freqBody.Length;
            await resp.OutputStream.WriteAsync(freqBody, ct);
            resp.Close();
            return;
        }

        resp.StatusCode = 404;
        resp.Close();
    }

    /// <summary>
    /// Keep the WebSocket open by reading (and discarding) incoming frames.
    /// This lets us detect disconnects.
    /// </summary>
    private static async Task DrainWebSocketAsync(WebSocket ws, CancellationToken ct)
    {
        var buf = new byte[256];
        var seg = new ArraySegment<byte>(buf);
        try
        {
            while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var result = await ws.ReceiveAsync(seg, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
                    break;
                }
            }
        }
        catch { /* client disconnected */ }
    }

    // ── Embedded HTML page ───────────────────────────────────────────────────

    private string BuildPage() => $$"""
        <!DOCTYPE html>
        <html lang="ja">
        <head>
        <meta charset="UTF-8"/>
        <meta name="viewport" content="width=device-width, initial-scale=1"/>
        <title>AITextHook — OCR Live</title>
        <style>
          :root {
            --bg: #1a1a2e;
            --surface: #16213e;
            --accent: #e94560;
            --text-main: #eaeaea;
            --text-dim: #888;
            --border: #2a2a4e;
          }
          * { box-sizing: border-box; margin: 0; padding: 0; }
          body {
            background: var(--bg);
            color: var(--text-main);
            font-family: "Noto Sans JP", "Yu Gothic", "Meiryo", sans-serif;
            display: flex;
            flex-direction: column;
            min-height: 100vh;
            padding: 1.5rem;
            gap: 1.5rem;
          }
          header {
            display: flex;
            align-items: center;
            gap: 1rem;
          }
          h1 { font-size: 1.1rem; color: var(--text-dim); font-weight: 400; }
          #status-dot {
            width: 10px; height: 10px;
            border-radius: 50%;
            background: #555;
            flex-shrink: 0;
          }
          #status-dot.connected { background: #4caf50; box-shadow: 0 0 6px #4caf50; }
          #status-dot.error     { background: var(--accent); box-shadow: 0 0 6px var(--accent); }
          #top-row {
            display: flex;
            gap: 1rem;
            align-items: stretch;
          }
          #latest-card {
            background: var(--surface);
            border: 1px solid var(--border);
            border-radius: 12px;
            padding: 1.5rem 2rem;
            flex: 1;
            min-width: 0;
          }
          #latest-label {
            font-size: 0.75rem;
            text-transform: uppercase;
            letter-spacing: 0.1em;
            color: var(--text-dim);
            margin-bottom: 0.75rem;
          }
          #latest-text {
            font-size: clamp(1.6rem, 4vw, 2.8rem);
            line-height: 1.5;
            word-break: break-all;
            min-height: 3rem;
          }
          #freq-panel {
            background: var(--surface);
            border: 1px solid var(--border);
            border-radius: 12px;
            padding: 1rem 1.5rem;
            display: flex;
            flex-direction: column;
            justify-content: center;
            gap: 0.5rem;
            width: 220px;
            flex-shrink: 0;
            transition: border-color 0.2s;
          }
          #freq-panel.active { border-color: var(--accent); }
          #freq-panel-label {
            font-size: 0.75rem;
            text-transform: uppercase;
            letter-spacing: 0.1em;
            color: var(--text-dim);
          }
          #freq-panel-body {
            display: flex;
            flex-direction: column;
            gap: 0.3rem;
          }
          #freq-panel-top {
            display: flex;
            align-items: baseline;
            gap: 0.5rem;
            flex-wrap: wrap;
          }
          #ft-word {
            font-size: 1.4rem;
            font-weight: 700;
            color: var(--text-main);
          }
          #ft-rank {
            font-size: 0.82rem;
            color: #7ec8e3;
          }
          #ft-bar {
            height: 5px;
            background: var(--border);
            border-radius: 3px;
            overflow: hidden;
          }
          #ft-fill {
            height: 100%;
            border-radius: 3px;
            background: linear-gradient(90deg, #4caf50, #7ec8e3);
            transition: width 0.35s ease;
            width: 0%;
          }
          #history-section h2 {
            font-size: 0.85rem;
            text-transform: uppercase;
            letter-spacing: 0.08em;
            color: var(--text-dim);
            margin-bottom: 0.75rem;
          }
          #history-list {
            list-style: none;
            display: flex;
            flex-direction: column;
            gap: 0.4rem;
            max-height: 55vh;
            overflow-y: auto;
            padding-right: 0.25rem;
          }
          #history-list::-webkit-scrollbar { width: 5px; }
          #history-list::-webkit-scrollbar-track { background: transparent; }
          #history-list::-webkit-scrollbar-thumb { background: var(--border); border-radius: 3px; }
          #history-list li {
            background: var(--surface);
            border: 1px solid var(--border);
            border-radius: 8px;
            padding: 0.5rem 1rem;
            display: flex;
            gap: 1rem;
            align-items: baseline;
            cursor: pointer;
            transition: border-color 0.15s;
          }
          #history-list li:hover { border-color: var(--accent); }
          .hist-time {
            font-size: 0.7rem;
            color: var(--text-dim);
            white-space: nowrap;
            flex-shrink: 0;
          }
          .hist-text {
            font-size: 1rem;
            word-break: break-all;
          }
          footer {
            margin-top: auto;
            font-size: 0.7rem;
            color: var(--text-dim);
            text-align: center;
          }
        </style>
        </head>
        <body>
        <header>
          <div id="status-dot"></div>
          <h1>AITextHook — OCR Live Output</h1>
        </header>

        <div id="top-row">
          <div id="latest-card">
            <div id="latest-label">Latest</div>
            <div id="latest-text">Waiting for OCR results…</div>
          </div>

          <div id="freq-panel">
            <div id="freq-panel-label">Frequency</div>
            <div id="freq-panel-body">
              <div id="freq-panel-top">
                <span id="ft-word">—</span>
                <span id="ft-rank">Select text to look up</span>
              </div>
              <div id="ft-bar"><div id="ft-fill"></div></div>
            </div>
          </div>
        </div>

        <section id="history-section">
          <h2>History</h2>
          <ul id="history-list"></ul>
        </section>

        <footer>Click any history entry to copy · Select text to see its frequency</footer>

        <script>
          const MAX_HISTORY = {{_maxHistory}};
          const dot  = document.getElementById('status-dot');
          const latest = document.getElementById('latest-text');
          const histList = document.getElementById('history-list');

          let ws;
          function connect() {
            ws = new WebSocket('ws://localhost:' + location.port + '/ws');

            ws.onopen = () => {
              dot.className = 'connected';
            };

            ws.onclose = () => {
              dot.className = 'error';
              setTimeout(connect, 2000); // auto-reconnect
            };

            ws.onerror = () => {
              dot.className = 'error';
            };

            ws.onmessage = (e) => {
              const msg = JSON.parse(e.data);
              // Update latest text
              latest.textContent = msg.text;

              // Prepend to history — skip if fuzzy-duplicate of the current top entry
              const topText = histList.firstElementChild?.querySelector('.hist-text')?.textContent;
              if (!isFuzzyDuplicate(msg.text, topText)) {
                const li = document.createElement('li');
                li.innerHTML =
                  '<span class="hist-time">' + msg.time + '</span>' +
                  '<span class="hist-text">' + escHtml(msg.text) + '</span>';
                li.addEventListener('click', () => navigator.clipboard.writeText(msg.text));
                histList.prepend(li);

                // Trim to max
                while (histList.children.length > MAX_HISTORY) {
                  histList.removeChild(histList.lastChild);
                }
              }
            };
          }

          function escHtml(s) {
            return s.replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;');
          }

          function isFuzzyDuplicate(a, b) {
            if (!a || !b) return false;
            if (a === b) return true;
            const maxLen = Math.max(a.length, b.length);
            const dist = levenshtein(a, b);
            const threshold = Math.max(2, Math.floor(maxLen / 10));
            return dist <= threshold;
          }

          function levenshtein(s, t) {
            const n = s.length, m = t.length;
            const d = Array.from({length: n + 1}, () => new Array(m + 1).fill(0));
            for (let i = 0; i <= n; i++) d[i][0] = i;
            for (let j = 0; j <= m; j++) d[0][j] = j;
            for (let i = 1; i <= n; i++) {
              for (let j = 1; j <= m; j++) {
                const cost = s[i-1] === t[j-1] ? 0 : 1;
                d[i][j] = Math.min(d[i-1][j] + 1, d[i][j-1] + 1, d[i-1][j-1] + cost);
              }
            }
            return d[n][m];
          }

          // ── Frequency panel on text selection ────────────────────────────
          const freqPanel = document.getElementById('freq-panel');
          const ftWord    = document.getElementById('ft-word');
          const ftRank    = document.getElementById('ft-rank');
          const ftFill    = document.getElementById('ft-fill');
          const TOTAL_WORDS = 500000; // approximate vocab size for bar scaling

          document.addEventListener('mouseup', async () => {
            const sel = window.getSelection();
            const word = sel ? sel.toString().trim() : '';
            if (!word) return;

            try {
              const res = await fetch('/freq?word=' + encodeURIComponent(word));
              const data = await res.json();
              ftWord.textContent = data.word;
              if (data.found) {
                ftRank.textContent = `Rank #${data.rank.toLocaleString()}`;
                // bar: rank 1 = 100% fill, higher rank = less fill (log scale)
                const pct = Math.max(2, 100 - (Math.log10(data.rank) / Math.log10(TOTAL_WORDS)) * 100);
                ftFill.style.width = pct.toFixed(1) + '%';
                freqPanel.classList.add('active');
              } else {
                ftRank.textContent = 'Not in frequency list';
                ftFill.style.width = '0%';
                freqPanel.classList.remove('active');
              }
            } catch (err) {
              ftWord.textContent = '—';
              ftRank.textContent = 'Error fetching data';
              ftFill.style.width = '0%';
              freqPanel.classList.remove('active');
            }
          });

          // Inherit port from page URL (since WS runs on same port)
          connect();
        </script>
        </body>
        </html>
        """;
}
