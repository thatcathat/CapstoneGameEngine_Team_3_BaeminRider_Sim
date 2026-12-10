# 사건 뷰어용 로컬 서버: 이 컴퓨터에서만 열리고, 파일을 고치면 새로고침만으로 반영된다(캐시 안 함).
import functools, http.server, pathlib

ROOT = pathlib.Path(__file__).resolve().parents[2]


class Handler(http.server.SimpleHTTPRequestHandler):
    extensions_map = {**http.server.SimpleHTTPRequestHandler.extensions_map, ".js": "text/javascript"}

    def end_headers(self):
        self.send_header("Cache-Control", "no-store" if "IncidentViewer" in self.path else "max-age=3600")
        super().end_headers()

    def do_GET(self):
        if self.path == "/":
            self.send_response(302)
            self.send_header("Location", "/Tools/IncidentViewer/index.html")
            self.end_headers()
        else:
            super().do_GET()

    def log_message(self, *args):
        pass


if __name__ == "__main__":
    print("http://localhost:8377/")
    http.server.ThreadingHTTPServer(("127.0.0.1", 8377), functools.partial(Handler, directory=str(ROOT))).serve_forever()
