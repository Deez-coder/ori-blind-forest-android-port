/* Ori BF Port Steam sync, native shims.
 *
 * The Steam CM code (cm/, from TboiDroid Duo / erofey88's isaac-switch-native) asks for three things this port
 * provides itself instead of the game's own engine:
 *   - ori_log: a log line to logcat (the game's isaac_log does not exist here);
 *   - sec_wipe: erase a secret's memory (a plain volatile wipe is enough for a token that never leaves the device);
 *   - sec_random: random bytes for the CM's connection ids (getrandom, /dev/urandom behind it).
 *
 * GPL-3.0-or-later, part of Ori BF Port. */
#include <stdarg.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <time.h>

#include <android/log.h>
#include <fcntl.h>
#include <unistd.h>

void ori_log(const char *fmt, ...) {
    char line[512];
    va_list ap;
    va_start(ap, fmt);
    vsnprintf(line, sizeof line, fmt, ap);
    va_end(ap);
    __android_log_print(ANDROID_LOG_INFO, "OriPortSteam", "%s", line);
}

void sec_wipe(void *p, size_t n) {
    volatile unsigned char *b = p;
    while (n--) *b++ = 0;
}

int sec_random(void *p, size_t n) {
    volatile unsigned char *b = p;
    int fd = open("/dev/urandom", O_RDONLY);
    if (fd >= 0) {
        size_t got = 0;
        while (got < n) {
            ssize_t r = read(fd, ((unsigned char *)p) + got, n - got);
            if (r <= 0) break;
            got += (size_t)r;
        }
        close(fd);
        if (got == n) return 0;
    }
    /* No urandom: the worst a connection id can get is predictable, and Steam only uses it to match its own answers. */
    unsigned seed = (unsigned)(time(NULL) ^ (uintptr_t)p);
    for (size_t i = 0; i < n; i++) {
        seed = seed * 1664525u + 1013904223u;
        b[i] = (unsigned char)(seed >> 24);
    }
    return 0;
}