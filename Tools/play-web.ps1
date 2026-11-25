# Plays the Web build on this computer: serves Builds\Web at http://localhost:8765/ and opens it in the browser.
# A Web build cannot be opened by double clicking its index.html, because browsers do not let a page
# load the game files straight from the disk. This small server is all it needs.
# Start it with "Play Web Build.bat" in the project folder. Close the window to stop it.

param([int]$Port = 8765, [switch]$NoBrowser)

$root = [IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $PSScriptRoot) "Builds\Web"))
if (-not (Test-Path -LiteralPath (Join-Path $root "index.html") -PathType Leaf)) {
    Write-Host "There is no Web build at $root yet."
    Write-Host "In Unity, use the menu Tools > Egg Crush > Build Web, then start this again."
    Read-Host "Press Enter to close"
    exit 1
}

$listener = New-Object System.Net.HttpListener
$listener.Prefixes.Add("http://localhost:$Port/")
try {
    $listener.Start()
}
catch {
    Write-Host "The local server could not start: $($_.Exception.Message)"
    Write-Host "If port $Port is already in use, the game may already be running: open http://localhost:$Port/ in your browser."
    Read-Host "Press Enter to close"
    exit 1
}

$types = @{
    ".html" = "text/html; charset=utf-8"
    ".js" = "application/javascript"
    ".css" = "text/css"
    ".json" = "application/json"
    ".webmanifest" = "application/manifest+json"
    ".wasm" = "application/wasm"
    ".png" = "image/png"
    ".jpg" = "image/jpeg"
    ".ico" = "image/x-icon"
}

Write-Host "Egg Crush is running at http://localhost:$Port/"
Write-Host "Leave this window open while you play. Close it to stop."
if (-not $NoBrowser) {
    Start-Process "http://localhost:$Port/"
}

$prefix = $root.TrimEnd('\') + '\'
while ($listener.IsListening) {
    $context = $listener.GetContext()
    try {
        $path = [Uri]::UnescapeDataString($context.Request.Url.AbsolutePath).TrimStart('/')
        if ($path -eq "") { $path = "index.html" }
        $file = [IO.Path]::GetFullPath((Join-Path $root $path))

        # Only files inside the build folder are served.
        if ($file.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $file -PathType Leaf)) {
            $bytes = [IO.File]::ReadAllBytes($file)
            $extension = [IO.Path]::GetExtension($file).ToLowerInvariant()
            if ($types.ContainsKey($extension)) {
                $context.Response.ContentType = $types[$extension]
            }
            else {
                $context.Response.ContentType = "application/octet-stream"
            }

            $context.Response.Headers["Cache-Control"] = "no-store"
            $context.Response.ContentLength64 = $bytes.Length
            $context.Response.OutputStream.Write($bytes, 0, $bytes.Length)
        }
        else {
            $context.Response.StatusCode = 404
        }
    }
    catch {
        # The browser closed the connection early. Nothing to do.
    }
    finally {
        try { $context.Response.Close() } catch { }
    }
}
