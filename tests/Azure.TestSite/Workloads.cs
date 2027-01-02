namespace Azure.TestSite;

/// <summary>
/// Pages for the capacity benchmark. They imitate the kinds of work real sites do (long image feeds,
/// streaming chat, animation, live tables, video) without copying any site.
/// </summary>
public static class Workloads
{
    public static IReadOnlyList<string> Kinds { get; } = ["feed", "chat", "canvas", "dashboard", "video"];

    public static string Get(string kind, string id) => Common(id) + kind switch
    {
        "feed" => """
            <main id="feed"></main>
            <script>
              const card = i => {
                const c = document.createElement('canvas'); c.width = 480; c.height = 320;
                const g = c.getContext('2d'), f = g.createLinearGradient(0, 0, 480, 320);
                f.addColorStop(0, `hsl(${i * 37 % 360} 70% 50%)`); f.addColorStop(1, `hsl(${i * 91 % 360} 70% 30%)`);
                g.fillStyle = f; g.fillRect(0, 0, 480, 320);
                for (let n = 0; n < 60; n++) { g.fillStyle = `hsl(${n * 6} 60% 60% / .5)`; g.fillRect(Math.random() * 480, Math.random() * 320, 30, 30); }
                const a = document.createElement('article'), img = new Image();
                img.src = c.toDataURL('image/jpeg', .8);
                a.append(img, Object.assign(document.createElement('p'), { textContent: `Post ${i} `.repeat(12) }));
                return a;
              };
              for (let i = 0; i < 120; i++) feed.append(card(i));
              let next = 120;
              setInterval(() => { feed.prepend(card(next++)); feed.lastChild.remove(); }, 2000);
              setInterval(() => scrollBy({ top: 200, behavior: 'smooth' }), 1500);
            </script>
            """,
        "chat" => """
            <main id="log"></main>
            <script>
              let line = null;
              new EventSource('/api/stream').onmessage = e => {
                if (!line || line.textContent.length > 300) {
                  line = log.appendChild(document.createElement('p'));
                  if (log.children.length > 200) log.firstChild.remove();
                }
                line.textContent += e.data + ' ';
                scrollTo(0, document.body.scrollHeight);
              };
            </script>
            """,
        "canvas" => """
            <canvas id="c" width="800" height="600"></canvas>
            <script>
              const g = c.getContext('2d'), dots = Array.from({ length: 400 }, () => [Math.random() * 800, Math.random() * 600, Math.random() * 4 - 2, Math.random() * 4 - 2]);
              (function draw() {
                g.fillStyle = '#10131a40'; g.fillRect(0, 0, 800, 600); g.fillStyle = '#5b9bff';
                for (const d of dots) { d[0] = (d[0] + d[2] + 800) % 800; d[1] = (d[1] + d[3] + 600) % 600; g.fillRect(d[0], d[1], 4, 4); }
                requestAnimationFrame(draw);
              })();
            </script>
            """,
        "dashboard" => """
            <table id="t"></table>
            <script>
              for (let r = 0; r < 200; r++) { const row = t.insertRow(); for (let k = 0; k < 10; k++) row.insertCell().textContent = '0'; }
              setInterval(() => { for (let n = 0; n < 200; n++) t.rows[Math.random() * 200 | 0].cells[Math.random() * 10 | 0].textContent = (Math.random() * 1e4).toFixed(2); }, 500);
            </script>
            """,
        "video" => """
            <canvas id="src" width="640" height="360" hidden></canvas><video id="v" muted autoplay playsinline style="width:100%"></video>
            <script>
              const g = src.getContext('2d'); let n = 0;
              setInterval(() => { g.fillStyle = `hsl(${n++ % 360} 60% 40%)`; g.fillRect(0, 0, 640, 360); g.fillStyle = 'white'; g.font = '60px sans-serif'; g.fillText(n, 40, 200); }, 33);
              v.srcObject = src.captureStream(30);
            </script>
            """,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown workload."),
    };

    private static string Common(string id) => $$"""
        <style>body { background: #10131a; color: #dde; font: 15px sans-serif } img { width: 100% }</style>
        <script>
          window.marker = crypto.getRandomValues(new Uint32Array(1))[0]; window.frames_ = 0;
          setInterval(() => fetch('/api/beat?id={{id}}').catch(() => 0), 1000);
          (function count() { window.frames_++; requestAnimationFrame(count); })();
        </script>
        """;
}
