// Posts the normal close message to the windows of the programs wayPoint names, and ends. It runs with administrator
// rights after the pilot's yes to Windows, so it has no runtime, reads no file, no setting and no environment.
//   WayPoint.CloseHelper.exe <wayPoint's id>:<its start> <id>:<start>:"<path>" ...
// Starts are FILETIMEs. Paths are Windows' own device paths: a drive letter can mean another place in another sign-in.
// Exit code 0: the list was taken. 1: refused, and nothing was asked to close.

typedef unsigned short wide;
typedef unsigned int u32;
typedef unsigned long long u64;
typedef void *handle;
#define API(type) __declspec(dllimport) type __stdcall

API(void) ExitProcess(u32);
API(int) SetDefaultDllDirectories(u32);
API(const wide *) GetCommandLineW(void);
API(handle) GetCurrentProcess(void);
API(handle) OpenProcess(u32, int, u32);
API(int) CloseHandle(handle);
API(u32) WaitForSingleObject(handle, u32);
API(int) GetProcessTimes(handle, u64 *, u64 *, u64 *, u64 *);
API(int) QueryFullProcessImageNameW(handle, u32, wide *, u32 *);
API(int) CompareStringOrdinal(const wide *, int, const wide *, int, int);
API(int) NtQueryInformationProcess(handle, int, void *, u32, u32 *);
API(int) EnumWindows(int(__stdcall *)(handle, u64), u64);
API(int) IsWindowVisible(handle);
API(int) IsWindowEnabled(handle);
API(handle) GetWindow(handle, u32);
API(u32) GetWindowThreadProcessId(handle, u32 *);
API(int) GetClassNameW(handle, wide *, int);
API(int) GetWindowRect(handle, int *);
API(int) PostMessageW(handle, u32, u64, u64);

enum { MOST = 16, WINDOWS = 64, LONGEST = 32768 };
enum { SYSTEM32_ONLY = 0x800, LIMITED_AND_WAIT = 0x101000, STILL_RUNS = 258, NATIVE = 1, OWNER = 4, WM_CLOSE = 0x10, EQUAL = 2 };

static struct { u32 id; u64 start; const wide *path; u32 length; } programs[MOST];
static wide own[LONGEST], other[LONGEST];
static struct { u32 process; int count, asking; handle list[WINDOWS]; } seen;

static int same(const wide *one, u32 length, const wide *two, u32 its) {
    return CompareStringOrdinal(one, (int)length, two, (int)its, 1) == EQUAL;
}

static u32 path_of(handle process, wide *into) {
    u32 length = LONGEST;
    return QueryFullProcessImageNameW(process, NATIVE, into, &length) ? length : 0;
}

static u64 start_of(handle process) {
    u64 made, ended, kernel, user;
    return GetProcessTimes(process, &made, &ended, &kernel, &user) ? made : 0;
}

// The very process, still running. While its handle is held, its id can't pass to another program.
static handle hold(u32 id, u64 start) {
    handle process = OpenProcess(LIMITED_AND_WAIT, 0, id);
    if (process && start && start_of(process) == start && WaitForSingleObject(process, 0) == STILL_RUNS) return process;
    if (process) CloseHandle(process);
    return 0;
}

static int number(const wide **at, u64 most, u64 *value) {
    const wide *from = *at;
    for (*value = 0; **at >= '0' && **at <= '9'; ++*at) {
        u32 digit = **at - '0';
        if (*value > (most - digit) / 10) return 0;
        *value = *value * 10 + digit;
    }
    return *at != from && *value;
}

static int id_and_start(const wide **at, u32 *id, u64 *start) {
    u64 value;
    if (!number(at, 0xFFFFFFFF, &value) || *(*at)++ != ':') return 0;
    *id = (u32)value;
    return number(at, 0x7FFFFFFFFFFFFFFF, start);
}

static int gap(const wide **at) {
    const wide *from = *at;
    while (**at == ' ') ++*at;
    return *at != from;
}

// Asked for only by the wayPoint that lies beside this file and started it.
static int called_by_waypoint(u32 id, u64 start) {
    static const wide name[] = L"WayPoint.App.exe";
    u64 basic[6];
    u32 length = path_of(GetCurrentProcess(), own), folder = length, its;
    handle caller;
    int is;
    while (folder && own[folder - 1] != '\\') --folder;
    if (!folder || NtQueryInformationProcess(GetCurrentProcess(), 0, basic, sizeof basic, 0) < 0 || (u32)basic[5] != id) return 0;
    // Made after this one, it got the id of the real caller, which has ended.
    if (start > start_of(GetCurrentProcess()) || !(caller = hold(id, start))) return 0;
    its = path_of(caller, other);
    is = its > folder && same(own, folder, other, folder) && same(other + folder, its - folder, name, sizeof name / sizeof *name - 1);
    CloseHandle(caller);
    return is;
}

static int __stdcall note(handle window, u64 unused) {
    static const wide dialog[] = L"#32770", empty[] = L"Internet Explorer_Hidden";
    wide kind[32];
    int at[4];
    u32 process = 0, length;
    handle owner;
    (void)unused;
    GetWindowThreadProcessId(window, &process);
    if (process != seen.process || !IsWindowVisible(window)) return 1;
    owner = GetWindow(window, OWNER);
    length = (u32)GetClassNameW(window, kind, sizeof kind / sizeof *kind);
    if (!IsWindowEnabled(window) || (owner && !IsWindowEnabled(owner))
        || same(kind, length, dialog, sizeof dialog / sizeof *dialog - 1)) seen.asking = 1;
    // No window the pilot can see; ToolProcess.cs holds the same rule.
    if (same(kind, length, empty, sizeof empty / sizeof *empty - 1) || !GetWindowRect(window, at) || at[2] <= at[0] || at[3] <= at[1]) return 1;
    if (seen.count < WINDOWS) seen.list[seen.count++] = window;
    return 1;
}

static void ask(u32 id, u64 start, const wide *path, u32 length) {
    handle process = hold(id, start);
    u32 its = process ? path_of(process, other) : 0;
    if (its && same(path, length, other, its)) {
        seen.process = id;
        seen.count = seen.asking = 0;
        EnumWindows(note, 0);
        // A program that asks something gets nothing: a close would be an answer.
        for (int i = 0; i < seen.count && !seen.asking; i++) {
            u32 now = 0;
            GetWindowThreadProcessId(seen.list[i], &now);
            if (now == id) PostMessageW(seen.list[i], WM_CLOSE, 0, 0);
        }
    }
    if (process) CloseHandle(process);
}

static u32 run(void) {
    const wide *at = GetCommandLineW();
    u32 caller, count = 0;
    u64 start;
    if (*at == '"') {
        do ++at; while (*at && *at != '"');
        if (!*at++) return 1;
    } else while (*at && *at != ' ') ++at;
    if (!gap(&at) || !id_and_start(&at, &caller, &start)) return 1;
    while (gap(&at) && *at) {
        if (count == MOST || !id_and_start(&at, &programs[count].id, &programs[count].start) || *at++ != ':' || *at++ != '"') return 1;
        programs[count].path = at;
        while (*at && *at != '"') ++at;
        programs[count].length = (u32)(at - programs[count].path);
        if (!*at++ || !programs[count++].length) return 1;
    }
    // The whole list is read before any of it counts.
    if (*at || !count || !called_by_waypoint(caller, start)) return 1;
    for (u32 i = 0; i < count; i++) ask(programs[i].id, programs[i].start, programs[i].path, programs[i].length);
    return 0;
}

void entry(void) {
    SetDefaultDllDirectories(SYSTEM32_ONLY);
    ExitProcess(run());
}
