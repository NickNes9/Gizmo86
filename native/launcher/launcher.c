#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <wchar.h>
#include <string.h>

#define PATH_CAP 32768

static BOOL JoinPath(wchar_t *output, size_t capacity, const wchar_t *directory, const wchar_t *name) {
    size_t directoryLength = wcslen(directory);
    size_t nameLength = wcslen(name);
    if (directoryLength + 1 + nameLength + 1 > capacity) return FALSE;
    memcpy(output, directory, directoryLength * sizeof(wchar_t));
    output[directoryLength] = L'\\';
    memcpy(output + directoryLength + 1, name, (nameLength + 1) * sizeof(wchar_t));
    return TRUE;
}

static BOOL WritableDirectory(const wchar_t *path) {
    if (!CreateDirectoryW(path, NULL) && GetLastError() != ERROR_ALREADY_EXISTS) return FALSE;
    wchar_t probe[MAX_PATH];
    if (!GetTempFileNameW(path, L"G86", 0, probe)) return FALSE;
    return DeleteFileW(probe);
}

static BOOL ChooseSettingsDirectory(const wchar_t *root, wchar_t *output, size_t capacity) {
    if (JoinPath(output, capacity, root, L"Settings") && WritableDirectory(output)) return TRUE;

    // If the release folder is read-only (for example, under Program Files), preserve the
    // existing per-user location instead of making launch fail.
    wchar_t localAppData[PATH_CAP];
    DWORD length = GetEnvironmentVariableW(L"LOCALAPPDATA", localAppData, PATH_CAP);
    if (length == 0 || length >= PATH_CAP || !JoinPath(output, capacity, localAppData, L"Gizmo86"))
        return FALSE;
    return WritableDirectory(output);
}

static void ShowError(const wchar_t *message) {
    MessageBoxW(NULL, message, L"Gizmo 86", MB_OK | MB_ICONERROR);
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE previous, PWSTR commandLine, int showCommand) {
    (void)instance;
    (void)previous;
    (void)commandLine;
    (void)showCommand;

    wchar_t modulePath[PATH_CAP];
    DWORD length = GetModuleFileNameW(NULL, modulePath, PATH_CAP);
    if (length == 0 || length >= PATH_CAP) {
        ShowError(L"Gizmo 86 could not locate its launcher folder.");
        return 1;
    }

    wchar_t *separator = wcsrchr(modulePath, L'\\');
    if (!separator) separator = wcsrchr(modulePath, L'/');
    if (!separator) {
        ShowError(L"Gizmo 86 could not locate its launcher folder.");
        return 1;
    }
    *separator = L'\0';

    wchar_t dataDirectory[PATH_CAP], appPath[PATH_CAP], settingsDirectory[PATH_CAP];
    if (!JoinPath(dataDirectory, PATH_CAP, modulePath, L"Data") ||
        !JoinPath(appPath, PATH_CAP, dataDirectory, L"Gizmo86.Desktop.exe")) {
        ShowError(L"The Gizmo 86 release folder path is too long.");
        return 1;
    }
    if (GetFileAttributesW(appPath) == INVALID_FILE_ATTRIBUTES) {
        ShowError(L"Gizmo 86 could not find Data\\Gizmo86.Desktop.exe. Keep the Data folder beside the launcher.");
        return 1;
    }

    if (ChooseSettingsDirectory(modulePath, settingsDirectory, PATH_CAP))
        SetEnvironmentVariableW(L"GIZMO86_SETTINGS_DIR", settingsDirectory);
    else
        SetEnvironmentVariableW(L"GIZMO86_SETTINGS_DIR", NULL);

    wchar_t processCommandLine[PATH_CAP];
    size_t appLength = wcslen(appPath);
    if (appLength + 3 > PATH_CAP) {
        ShowError(L"The Gizmo 86 application path is too long.");
        return 1;
    }
    processCommandLine[0] = L'"';
    memcpy(processCommandLine + 1, appPath, appLength * sizeof(wchar_t));
    processCommandLine[appLength + 1] = L'"';
    processCommandLine[appLength + 2] = L'\0';

    STARTUPINFOW startup = {0};
    startup.cb = sizeof(startup);
    PROCESS_INFORMATION process = {0};
    if (!CreateProcessW(appPath, processCommandLine, NULL, NULL, FALSE, 0, NULL,
                        dataDirectory, &startup, &process)) {
        ShowError(L"Gizmo 86 could not start. Check that the Data folder is complete and try again.");
        return 1;
    }

    CloseHandle(process.hThread);
    CloseHandle(process.hProcess);
    return 0;
}
