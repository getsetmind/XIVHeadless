// Clone the patchable game trees on APFS. This must never fall back to a
// byte copy or link to a writable file in the regular installation.
#ifdef XIV_CLONE_TEST
#define _GNU_SOURCE
#endif
#include <sys/stat.h>
#include <sys/types.h>
#include <errno.h>
#include <fcntl.h>
#include <fts.h>
#include <limits.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

#ifdef __APPLE__
#include <sys/clonefile.h>
#include <sys/stdio.h>
#define MODIFIED(st) ((st)->st_mtimespec)
#elif defined(XIV_CLONE_TEST)
// The test harness supplies a small-file substitute on Linux only.
extern int clonefile(const char *, const char *, int);
#define CLONE_NOFOLLOW 1
#define MODIFIED(st) ((st)->st_mtim)
#else
#error This helper requires macOS
#endif

static int by_name(const FTSENT **a, const FTSENT **b) {
    return strcmp((*a)->fts_name, (*b)->fts_name);
}

static int fail(const char *path, const char *message) {
    fprintf(stderr, "%s: %s\n", message, path);
    return 1;
}

static int clone_error(const char *path) {
    if (errno == EXDEV || errno == ENOTSUP || errno == ENOSYS)
        return fail(path, "Cloning requires the same APFS volume. Set XIVHEADLESS_CLIENT_ROOT to a directory on the game volume");
    return fail(path, strerror(errno));
}

// Publish only a fully verified staging directory. A second prepare can
// finish first. In that case the caller must verify the winning directory.
static int publish(const char *stage, const char *destination) {
    struct stat st;
    if (lstat(stage, &st) || !S_ISDIR(st.st_mode))
        return fail(stage, "Expected a private staging directory");
#ifdef __APPLE__
    int result = renamex_np(stage, destination, RENAME_EXCL);
#else
    int result = renameat2(AT_FDCWD, stage, AT_FDCWD, destination, RENAME_NOREPLACE);
#endif
    if (!result) return 0;
    if (errno == EEXIST) return 2;
    return fail(destination, strerror(errno));
}

// A stamp describes the file names, lengths and modification times, not
// the game contents. Only the small boot files and executables are hashed
// separately by the launcher. Sorting makes the stamp stable across clones.
static int walk(char *root, const char *destination, int private_files) {
    char *paths[] = { root, NULL };
    const size_t base = strlen(root);
    struct stat created = {0};
    FTS *tree = fts_open(paths, FTS_PHYSICAL | FTS_NOCHDIR, by_name);
    if (!tree) return fail(root, strerror(errno));
    int result = 0;
    for (;;) {
        errno = 0;
        FTSENT *entry = fts_read(tree);
        if (!entry) {
            if (errno) result = fail(root, strerror(errno));
            break;
        }
        if (entry->fts_info == FTS_DP) continue;
        const int directory = entry->fts_info == FTS_D;
        if (!directory && (entry->fts_info != FTS_F || !entry->fts_level)) {
            result = fail(entry->fts_path, entry->fts_errno ? strerror(entry->fts_errno) :
                "Expected an ordinary file or directory without symbolic links");
            break;
        }
        const char *suffix = entry->fts_path + base;
        const struct stat *st = entry->fts_statp;
        if (private_files && !directory && st->st_nlink != 1) {
            result = fail(entry->fts_path, "Linked files are not allowed in the private client");
            break;
        }
        if (!destination) {
            // Length-prefix names to handle whitespace and embedded newlines.
            if (printf("%c%zu:%s", directory ? 'D' : 'F', strlen(suffix), suffix) < 0 ||
                (!directory && printf(":%lld:%lld:%ld", (long long)st->st_size,
                    (long long)MODIFIED(st).tv_sec, MODIFIED(st).tv_nsec) < 0) ||
                putchar('\n') == EOF) {
                result = fail(root, "Could not write metadata");
                break;
            }
            continue;
        }
        char out[PATH_MAX];
        const int len = snprintf(out, sizeof(out), "%s%s", destination, suffix);
        if (len <= 0 || len >= (int)sizeof(out)) {
            result = fail(entry->fts_path, "Client path too long");
            break;
        }
        if (directory) {
            if (entry->fts_level && created.st_dev == st->st_dev && created.st_ino == st->st_ino) {
                result = fail(out, "Destination must be outside the source");
                break;
            }
            if (mkdir(out, 0700) || (!entry->fts_level && lstat(out, &created))) {
                result = clone_error(out);
                break;
            }
            if (st->st_dev != created.st_dev) {
                errno = EXDEV;
                result = clone_error(out);
                break;
            }
        } else if (clonefile(entry->fts_path, out, CLONE_NOFOLLOW)) {
            result = clone_error(entry->fts_path);
            break;
        }
    }
    if (fts_close(tree) || fflush(stdout)) result = 1;
    return result;
}

int main(int argc, char **argv) {
    if (argc == 4 && !strcmp(argv[1], "publish")) return publish(argv[2], argv[3]);
    if (argc == 4 && !strcmp(argv[1], "clone")) return walk(argv[2], argv[3], 0);
    if (argc == 3 && !strcmp(argv[1], "stamp")) return walk(argv[2], NULL, 0);
    if (argc == 3 && !strcmp(argv[1], "verify")) return walk(argv[2], NULL, 1);
    fputs("Usage: xiv-clone clone SOURCE NEW_DIRECTORY | stamp SOURCE | verify DIRECTORY | publish STAGE NEW_DIRECTORY\n", stderr);
    return 64;
}
