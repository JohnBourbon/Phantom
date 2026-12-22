/*
 * nkdns: tiny DNS responder for the Phantom route module.
 * Answers A queries for the names in the config file with their IPv4 address, and every other
 * type (AAAA included) for those names with an empty NOERROR answer. busybox dnsd replied
 * "not implemented" to AAAA, and Android then fails the whole lookup on phones with IPv6.
 * Config: one "name ipv4" per line, re-read on every query.
 * Usage: nkdns <config> [port]   (listens on 127.0.0.1)
 */
#include <arpa/inet.h>
#include <ctype.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/socket.h>
#include <unistd.h>

static int lookup(const char *conf, const char *name, struct in_addr *out) {
    FILE *f = fopen(conf, "r");
    if (!f) return 0;
    char line[300], n[256], ip[64];
    int found = 0;
    while (fgets(line, sizeof line, f)) {
        if (sscanf(line, "%255s %63s", n, ip) != 2) continue;
        if (strcasecmp(n, name) == 0 && inet_pton(AF_INET, ip, out) == 1) { found = 1; break; }
    }
    fclose(f);
    return found;
}

int main(int argc, char **argv) {
    if (argc < 2) { fprintf(stderr, "usage: nkdns <config> [port]\n"); return 1; }
    int port = argc > 2 ? atoi(argv[2]) : 5300;
    int s = socket(AF_INET, SOCK_DGRAM, 0);
    struct sockaddr_in a = {0};
    a.sin_family = AF_INET;
    a.sin_port = htons(port);
    a.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    if (s < 0 || bind(s, (struct sockaddr *)&a, sizeof a) < 0) { perror("bind"); return 1; }
    unsigned char q[512], r[600];
    for (;;) {
        struct sockaddr_in c;
        socklen_t cl = sizeof c;
        ssize_t len = recvfrom(s, q, sizeof q, 0, (struct sockaddr *)&c, &cl);
        if (len < 17 || (q[2] & 0x80) || q[4] != 0 || q[5] != 1) continue;
        char name[256];
        size_t p = 12, o = 0;
        int ok = 1;
        while (p < (size_t)len && q[p]) {
            unsigned l = q[p++];
            if (l > 63 || p + l > (size_t)len || o + l + 1 >= sizeof name) { ok = 0; break; }
            if (o) name[o++] = '.';
            for (unsigned i = 0; i < l; i++) name[o++] = (char)tolower(q[p++]);
        }
        name[o] = 0;
        if (!ok || p + 5 > (size_t)len) continue;
        size_t qend = p + 5;
        unsigned qtype = (q[p + 1] << 8) | q[p + 2];
        struct in_addr ip;
        int known = lookup(argv[1], name, &ip);
        memcpy(r, q, qend);
        r[2] = 0x84 | (q[2] & 0x01);      /* response, authoritative, keep RD */
        r[3] = known ? 0x80 : 0x85;        /* RA; REFUSED for names we do not serve */
        r[6] = r[7] = r[8] = r[9] = r[10] = r[11] = 0;
        size_t rl = qend;
        if (known && qtype == 1) {
            r[7] = 1;
            unsigned char ans[16] = {0xc0, 0x0c, 0, 1, 0, 1, 0, 0, 0, 60, 0, 4};
            memcpy(ans + 12, &ip, 4);
            memcpy(r + rl, ans, 16);
            rl += 16;
        }
        sendto(s, r, rl, 0, (struct sockaddr *)&c, cl);
    }
}
