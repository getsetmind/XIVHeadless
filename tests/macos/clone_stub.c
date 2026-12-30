// Linux fixture for the directory traversal in platform/macos/clone.c.
// Keep the fixture tiny. A real FFXIV tree must never reach this code.
#if !defined(XIV_CLONE_TEST) || !defined(__linux__)
#error Linux fixture only
#endif
#include <sys/stat.h>
#include <errno.h>
#include <fcntl.h>
#include <stdlib.h>
#include <unistd.h>

int clonefile(const char *src, const char *dst, int flags) {
    if (flags != 1 || getenv("NO_CLONES")) {
        errno = ENOTSUP;
        return -1;
    }
    int in = open(src, O_RDONLY | O_NOFOLLOW);
    if (in < 0) return -1;
    int rc = -1;
    struct stat s;
    char contents[4096];
    if (fstat(in, &s) || s.st_size > (off_t)sizeof(contents) || !S_ISREG(s.st_mode)) {
        errno = EFBIG;
    } else if (read(in, contents, sizeof(contents)) == s.st_size) {
        int out = open(dst, O_WRONLY | O_CREAT | O_EXCL, 0600);
        if (out >= 0) {
            struct timespec times[] = {s.st_atim, s.st_mtim};
            if (write(out, contents, s.st_size) == s.st_size) rc = futimens(out, times);
            close(out);
        }
    }
    close(in);
    return rc;
}
