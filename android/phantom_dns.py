#!/data/data/com.termux/files/usr/bin/python3
"""Tiny DNS for Phantom: NIKKE's login and lobby domains resolve to this server, the rest is forwarded."""
import socket, struct, threading

SERVER_IP = ""  # REQUIRED: this server's LAN IP, e.g. "192.168.1.50"
PORT = 5300
UPSTREAM = ("8.8.8.8", 53)
NAMES = {
    "aws-na-dr.intlgame.com", "aws-na.intlgame.com", "common-web.intlgame.com",
    "data-aws-na.intlgame.com", "li-sg.intlgame.com", "sg-vas.intlgame.com",
    "global-lobby.nikke-kr.com", "hmt-lobby.nikke-kr.com", "jp-lobby.nikke-kr.com",
    "kr-lobby.nikke-kr.com", "sea-lobby.nikke-kr.com", "us-lobby.nikke-kr.com",
    "na-community.playerinfinite.com", "www.jupiterlauncher.com",
}

def parse_q(d):
    i, parts = 12, []
    while d[i]:
        n = d[i]; parts.append(d[i + 1:i + 1 + n].decode(errors="ignore")); i += n + 1
    qtype = struct.unpack(">H", d[i + 1:i + 3])[0]
    return ".".join(parts).lower(), qtype, i + 5

def answer(d):
    name, qtype, end = parse_q(d)
    if name not in NAMES:
        return None
    hdr = d[:2] + b"\x81\x80" + d[4:6] + struct.pack(">HHH", 1 if qtype == 1 else 0, 0, 0)
    body = d[12:end]
    if qtype == 1:
        body += b"\xc0\x0c" + struct.pack(">HHIH", 1, 1, 60, 4) + socket.inet_aton(SERVER_IP)
    return hdr + body

def forward(d):
    f = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); f.settimeout(4)
    try:
        f.sendto(d, UPSTREAM); return f.recvfrom(4096)[0]
    except OSError:
        return None
    finally:
        f.close()

def handle(sock, d, addr):
    try:
        r = answer(d) or forward(d)
        if r: sock.sendto(r, addr)
    except Exception:
        pass

s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
if not SERVER_IP:
    raise SystemExit("phantom_dns.py: set SERVER_IP at the top of this file")
s.bind(("0.0.0.0", PORT))
while True:
    d, addr = s.recvfrom(4096)
    threading.Thread(target=handle, args=(s, d, addr), daemon=True).start()
