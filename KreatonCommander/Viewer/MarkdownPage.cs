using System.Net;
using System.Security.Cryptography;
using Markdig;

namespace KreatonCommander.Viewer;

/// <summary>Turns Markdown into a styled HTML page for the viewer's Markdown mode.</summary>
internal static class MarkdownPage
{
    /// <summary>Host name the viewer maps to the Markdown file's folder, so relative images and links work.</summary>
    public const string DocHost = "kc-doc.local";

    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        { ".md", ".markdown", ".mdown", ".mkd", ".mkdn" };

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()   // tables, task lists, footnotes, heading ids, auto links...
        .UseEmojiAndSmiley()
        .Build();

    public static bool IsMarkdown(string path) => Extensions.Contains(Path.GetExtension(path));

    public static string Build(string markdown, string title)
    {
        var body = Markdown.ToHtml(markdown, Pipeline);
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        // Only the viewer's own script runs; scripts in the document don't
        return $$"""
            <!DOCTYPE html>
            <html><head><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src https: http: data:; style-src 'unsafe-inline'; script-src 'nonce-{{nonce}}'">
            <base href="https://{{DocHost}}/">
            <title>{{WebUtility.HtmlEncode(title)}}</title>
            <style>{{Css}}</style>
            </head><body><article>
            {{body}}
            </article>
            <script nonce="{{nonce}}">{{Script}}</script>
            </body></html>
            """;
    }

    // Keys go to the viewer window (the page would otherwise swallow them); in-page anchors scroll here.
    private const string Script = """
        const keys = new Set(['Escape','1','2','3','4','n','p','N','P','F3']);
        document.addEventListener('keydown', e => {
          const ctrl = e.ctrlKey && !e.altKey;
          const plain = !e.ctrlKey && !e.altKey && !e.metaKey;
          if ((plain && keys.has(e.key)) || (ctrl && ['f','F','+','=','-'].includes(e.key))) {
            e.preventDefault();
            chrome.webview.postMessage((ctrl ? 'ctrl+' : '') + e.key.toLowerCase());
          }
        });
        document.addEventListener('click', e => {
          const a = e.target.closest('a[href^="#"]');
          if (!a) return;
          e.preventDefault();
          const id = decodeURIComponent(a.getAttribute('href').slice(1));
          const el = document.getElementById(id) || document.getElementsByName(id)[0];
          if (el) el.scrollIntoView();
        });
        """;

    private const string Css = """
        html { background: #fff; }
        body { margin: 0; font: 15px/1.6 "Segoe UI", system-ui, sans-serif; color: #1f2328; }
        article { max-width: 920px; margin: 0 auto; padding: 28px 36px 60px; }
        h1, h2, h3, h4, h5, h6 { margin: 1.4em 0 .6em; line-height: 1.25; font-weight: 600; }
        h1 { font-size: 2em; padding-bottom: .3em; border-bottom: 1px solid #d1d9e0; }
        h2 { font-size: 1.5em; padding-bottom: .3em; border-bottom: 1px solid #d1d9e0; }
        h3 { font-size: 1.25em; }
        article > :first-child { margin-top: 0; }
        p, ul, ol, table, pre, blockquote { margin: 0 0 1em; }
        a { color: #0969da; text-decoration: none; }
        a:hover { text-decoration: underline; }
        code, pre { font-family: Consolas, "Cascadia Mono", monospace; font-size: 13px; }
        code { background: #eff1f3; padding: .15em .35em; border-radius: 5px; }
        pre { background: #f6f8fa; padding: 14px 16px; border-radius: 6px; overflow: auto; line-height: 1.45; }
        pre code { background: none; padding: 0; }
        blockquote { color: #59636e; border-left: 4px solid #d1d9e0; padding: 0 1em; margin-left: 0; }
        table { border-collapse: collapse; display: block; overflow: auto; }
        th, td { border: 1px solid #d1d9e0; padding: 6px 13px; }
        th { font-weight: 600; background: #f6f8fa; }
        tr:nth-child(2n) td { background: #f9fafb; }
        img { max-width: 100%; }
        hr { border: 0; border-top: 1px solid #d1d9e0; margin: 1.5em 0; }
        ul.contains-task-list { list-style: none; padding-left: 1.2em; }
        .task-list-item input { margin-right: .4em; }
        """;
}
