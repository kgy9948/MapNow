// MapNowShell.dll — 탐색기 끌어서 놓기 확장 (DragDropHandlers, x64)
//  · 오른쪽 단추로 끌어 놓기: 메뉴에 'SwiftHaul 로 여기에 복사' · 'SwiftHaul 로 여기에 이동'
//  · 끌어서 놓기 대체 (HKCU\Software\NAMU.LABS\MapNow\DragDefault = 1 일 때만):
//    왼쪽 단추로 끌어 놓으면 탐색기가 CMF_DEFAULTONLY 로 묻는다 → MapNow 항목을 기본으로 → 탐색기 대신 MapNow 가 처리.
//    Shift = 이동, Ctrl = 복사, 그 밖에는 같은 드라이브면 이동 · 다르면 복사 (탐색기 규칙과 같음).
//    Alt(바로 가기) · Ctrl+Shift(바로 가기) · 실제 파일이 아닌 항목 · 같은 폴더 · 폴더를 그 안으로 = 탐색기가 그대로 처리.
//  설정은 MapNow 가 레지스트리에 써 둔 값만 읽고, 실제 일은 MapNow.exe --drop 으로 넘긴다 (탐색기 안에서는 아무것도 복사하지 않음).
// 빌드: build.cmd (MSVC, /MT 정적 링크)
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shellapi.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <string>
#include <vector>

static HMODULE g_mod;
static LONG g_objs, g_locks;
// {6A1E5C1B-3F4D-4B8E-9C2A-4D61A7B3E0F5}
static const CLSID CLSID_MapNowDrop = { 0x6a1e5c1b, 0x3f4d, 0x4b8e, { 0x9c, 0x2a, 0x4d, 0x61, 0xa7, 0xb3, 0xe0, 0xf5 } };
static const wchar_t* CfgKey = L"Software\\NAMU.LABS\\MapNow";

// 시험용: MAPNOW_SHELLTEST_<이름> 환경 변수가 있으면 레지스트리 대신 (등록하지 않고 DLL 만 불러 시험할 때)
static bool TestEnv(const wchar_t* name, wchar_t* buf, DWORD cch)
{
    wchar_t key[128]; wsprintfW(key, L"MAPNOW_SHELLTEST_%s", name);
    DWORD n = GetEnvironmentVariableW(key, buf, cch);
    return n > 0 && n < cch;
}
static std::wstring RegStr(const wchar_t* name, const wchar_t* def)
{
    wchar_t buf[2048]; DWORD cb = sizeof(buf);
    if (TestEnv(name, buf, ARRAYSIZE(buf))) return buf;
    if (RegGetValueW(HKEY_CURRENT_USER, CfgKey, name, RRF_RT_REG_SZ, nullptr, buf, &cb) == ERROR_SUCCESS) return buf;
    return def;
}
static DWORD RegDword(const wchar_t* name, DWORD def)
{
    DWORD v = 0, cb = sizeof(v);
    wchar_t t[32]; if (TestEnv(name, t, ARRAYSIZE(t))) return (DWORD)_wtoi(t);
    if (RegGetValueW(HKEY_CURRENT_USER, CfgKey, name, RRF_RT_REG_DWORD, nullptr, &v, &cb) == ERROR_SUCCESS) return v;
    return def;
}
static bool Exists(const std::wstring& p) { return GetFileAttributesW(p.c_str()) != INVALID_FILE_ATTRIBUTES; }
static std::wstring Parent(const std::wstring& p)
{
    std::wstring s = p; while (s.size() > 3 && s.back() == L'\\') s.pop_back();
    size_t i = s.find_last_of(L'\\'); if (i == std::wstring::npos) return L"";
    std::wstring r = s.substr(0, i); if (r.size() == 2 && r[1] == L':') r += L'\\';
    return r;
}
static std::wstring Volume(const std::wstring& p)
{
    wchar_t v[MAX_PATH]; if (GetVolumePathNameW(p.c_str(), v, MAX_PATH)) return v;
    return L"";
}
static bool SamePath(const std::wstring& a, const std::wstring& b)
{
    std::wstring x = a, y = b;
    while (x.size() > 3 && x.back() == L'\\') x.pop_back();
    while (y.size() > 3 && y.back() == L'\\') y.pop_back();
    return CompareStringOrdinal(x.c_str(), -1, y.c_str(), -1, TRUE) == CSTR_EQUAL;
}
static bool Inside(const std::wstring& child, const std::wstring& dir)
{
    std::wstring d = dir; if (d.empty() || d.back() != L'\\') d += L'\\';
    return child.size() >= d.size() && CompareStringOrdinal(child.c_str(), (int)d.size(), d.c_str(), (int)d.size(), TRUE) == CSTR_EQUAL;
}

class DropMenu : public IShellExtInit, public IContextMenu
{
    LONG _ref = 1;
    std::wstring _target;
    std::vector<std::wstring> _files;
public:
    DropMenu() { InterlockedIncrement(&g_objs); }
    ~DropMenu() { InterlockedDecrement(&g_objs); }

    // IUnknown
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == IID_IShellExtInit) *ppv = static_cast<IShellExtInit*>(this);
        else if (riid == IID_IContextMenu) *ppv = static_cast<IContextMenu*>(this);
        else { *ppv = nullptr; return E_NOINTERFACE; }
        AddRef(); return S_OK;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&_ref); }
    STDMETHODIMP_(ULONG) Release() override { LONG r = InterlockedDecrement(&_ref); if (r == 0) delete this; return r; }

    // IShellExtInit: pidlFolder = 놓은 곳, pdtobj = 끌고 온 것
    STDMETHODIMP Initialize(PCIDLIST_ABSOLUTE pidlFolder, IDataObject* pdtobj, HKEY) override
    {
        _files.clear(); _target.clear();
        if (!pidlFolder || !pdtobj) return E_INVALIDARG;
        wchar_t tgt[MAX_PATH * 4];
        if (!SHGetPathFromIDListEx(pidlFolder, tgt, ARRAYSIZE(tgt), GPFIDL_DEFAULT)) return E_FAIL;   // 휴대폰 · 압축 파일 안 같은 가상 폴더
        _target = tgt;
        FORMATETC fe = { CF_HDROP, nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL };
        STGMEDIUM sm = {};
        if (FAILED(pdtobj->GetData(&fe, &sm))) return E_FAIL;
        HDROP hd = (HDROP)GlobalLock(sm.hGlobal);
        if (hd)
        {
            UINT n = DragQueryFileW(hd, 0xFFFFFFFF, nullptr, 0);
            for (UINT i = 0; i < n; i++)
            {
                UINT len = DragQueryFileW(hd, i, nullptr, 0);
                std::wstring s(len + 1, L'\0');
                DragQueryFileW(hd, i, &s[0], len + 1);
                s.resize(len);
                if (!s.empty()) _files.push_back(s);
            }
            GlobalUnlock(sm.hGlobal);
        }
        ReleaseStgMedium(&sm);
        return _files.empty() ? E_FAIL : S_OK;
    }

    /// 0 = 맡지 않음, 1 = 복사, 2 = 이동
    int DefaultOp()
    {
        if (RegDword(L"DragDefault", 0) != 1) return 0;
        std::wstring exe = RegStr(L"Exe", L"");
        if (exe.empty() || !Exists(exe)) return 0;
        bool shift = GetKeyState(VK_SHIFT) < 0, ctrl = GetKeyState(VK_CONTROL) < 0, alt = GetKeyState(VK_MENU) < 0;
        if (alt || (shift && ctrl)) return 0;   // 바로 가기 만들기
        if (_target.empty() || !Exists(_target)) return 0;
        bool allSameFolder = true, sameVol = true;
        std::wstring tv = Volume(_target);
        for (auto& f : _files)
        {
            if (!Exists(f)) return 0;   // 실제 파일이 아님 (압축 파일 안 등)
            if (SamePath(f, _target) || Inside(_target, f)) return 0;   // 폴더를 그 안으로
            if (!SamePath(Parent(f), _target)) allSameFolder = false;
            if (CompareStringOrdinal(Volume(f).c_str(), -1, tv.c_str(), -1, TRUE) != CSTR_EQUAL) sameVol = false;
        }
        if (allSameFolder) return 0;   // 같은 폴더에 놓음 → 탐색기 (아무 일 없음)
        if (shift) return 2;
        if (ctrl) return 1;
        return sameVol ? 2 : 1;
    }

    // IContextMenu
    STDMETHODIMP QueryContextMenu(HMENU hmenu, UINT index, UINT idFirst, UINT idLast, UINT flags) override
    {
        if (idLast < idFirst + 1) return MAKE_HRESULT(SEVERITY_SUCCESS, 0, 0);
        std::wstring tc = RegStr(L"TextCopy", L"SwiftHaul \xB85C \xC5EC\xAE30\xC5D0 \xBCF5\xC0AC"), tm = RegStr(L"TextMove", L"SwiftHaul \xB85C \xC5EC\xAE30\xC5D0 \xC774\xB3D9");
        if (flags & CMF_DEFAULTONLY)
        {
            int op = DefaultOp();
            if (op == 0) return MAKE_HRESULT(SEVERITY_SUCCESS, 0, 0);
            UINT id = idFirst + (op == 2 ? 1 : 0);
            InsertMenuW(hmenu, index, MF_BYPOSITION | MF_STRING, id, (op == 2 ? tm : tc).c_str());
            SetMenuDefaultItem(hmenu, id, FALSE);
            return MAKE_HRESULT(SEVERITY_SUCCESS, 0, 2);
        }
        std::wstring exe = RegStr(L"Exe", L"");
        if (exe.empty() || !Exists(exe) || _target.empty()) return MAKE_HRESULT(SEVERITY_SUCCESS, 0, 0);
        InsertMenuW(hmenu, index++, MF_BYPOSITION | MF_STRING, idFirst + 0, tc.c_str());
        InsertMenuW(hmenu, index++, MF_BYPOSITION | MF_STRING, idFirst + 1, tm.c_str());
        InsertMenuW(hmenu, index++, MF_BYPOSITION | MF_SEPARATOR, 0, nullptr);
        return MAKE_HRESULT(SEVERITY_SUCCESS, 0, 2);
    }

    STDMETHODIMP InvokeCommand(LPCMINVOKECOMMANDINFO pici) override
    {
        if (!pici || HIWORD(pici->lpVerb) != 0) return E_INVALIDARG;
        UINT cmd = LOWORD(pici->lpVerb);
        if (cmd > 1) return E_INVALIDARG;
        std::wstring exe = RegStr(L"Exe", L"");
        if (exe.empty() || !Exists(exe)) return E_FAIL;
        // 목록 파일 (UTF-16, 줄마다 경로 하나) — MapNow 가 읽고 지움
        wchar_t tmp[MAX_PATH]; if (!GetTempPathW(MAX_PATH, tmp)) return E_FAIL;
        wchar_t list[MAX_PATH * 2];
        wsprintfW(list, L"%sMapNow-drop-%u-%u.txt", tmp, GetCurrentProcessId(), GetTickCount());
        HANDLE h = CreateFileW(list, GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_TEMPORARY, nullptr);
        if (h == INVALID_HANDLE_VALUE) return E_FAIL;
        std::wstring body = L"\xFEFF";
        for (auto& f : _files) { body += f; body += L"\r\n"; }
        DWORD w = 0;
        BOOL ok = WriteFile(h, body.data(), (DWORD)(body.size() * sizeof(wchar_t)), &w, nullptr);
        CloseHandle(h);
        if (!ok) { DeleteFileW(list); return E_FAIL; }
        std::wstring tgt = _target; if (!tgt.empty() && tgt.back() == L'\\') tgt += L'\\';   // "C:\" → "C:\\" (따옴표 앞 역슬래시)
        std::wstring cl = L"\"" + exe + L"\" --drop " + (cmd == 1 ? L"move" : L"copy") + L" \"" + tgt + L"\" \"@" + list + L"\"";
        STARTUPINFOW si = { sizeof(si) }; PROCESS_INFORMATION pi = {};
        AllowSetForegroundWindow(ASFW_ANY);
        if (!CreateProcessW(exe.c_str(), &cl[0], nullptr, nullptr, FALSE, 0, nullptr, nullptr, &si, &pi)) { DeleteFileW(list); return E_FAIL; }
        CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
        return S_OK;
    }

    STDMETHODIMP GetCommandString(UINT_PTR idCmd, UINT type, UINT*, LPSTR name, UINT cch) override
    {
        if (idCmd > 1) return E_INVALIDARG;
        if (type == GCS_VERBW) return StringCchCopyW((LPWSTR)name, cch, idCmd == 1 ? L"mapnow.move" : L"mapnow.copy") == S_OK ? S_OK : E_FAIL;
        if (type == GCS_VERBA) return lstrcpynA(name, idCmd == 1 ? "mapnow.move" : "mapnow.copy", cch) ? S_OK : E_FAIL;
        return E_NOTIMPL;
    }
private:
    static HRESULT StringCchCopyW(LPWSTR d, size_t cch, LPCWSTR s) { if (!d || cch == 0) return E_INVALIDARG; lstrcpynW(d, s, (int)cch); return S_OK; }
};

class Factory : public IClassFactory
{
    LONG _ref = 1;
public:
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == IID_IClassFactory) { *ppv = static_cast<IClassFactory*>(this); AddRef(); return S_OK; }
        *ppv = nullptr; return E_NOINTERFACE;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&_ref); }
    STDMETHODIMP_(ULONG) Release() override { LONG r = InterlockedDecrement(&_ref); if (r == 0) delete this; return r; }
    STDMETHODIMP CreateInstance(IUnknown* outer, REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        *ppv = nullptr;
        if (outer) return CLASS_E_NOAGGREGATION;
        auto* m = new (std::nothrow) DropMenu();
        if (!m) return E_OUTOFMEMORY;
        HRESULT hr = m->QueryInterface(riid, ppv);
        m->Release();
        return hr;
    }
    STDMETHODIMP LockServer(BOOL lock) override { if (lock) InterlockedIncrement(&g_locks); else InterlockedDecrement(&g_locks); return S_OK; }
};

STDAPI DllGetClassObject(REFCLSID clsid, REFIID riid, void** ppv)
{
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (clsid != CLSID_MapNowDrop) return CLASS_E_CLASSNOTAVAILABLE;
    auto* f = new (std::nothrow) Factory();
    if (!f) return E_OUTOFMEMORY;
    HRESULT hr = f->QueryInterface(riid, ppv);
    f->Release();
    return hr;
}

STDAPI DllCanUnloadNow() { return (g_objs == 0 && g_locks == 0) ? S_OK : S_FALSE; }

BOOL APIENTRY DllMain(HMODULE h, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH) { g_mod = h; DisableThreadLibraryCalls(h); }
    return TRUE;
}
