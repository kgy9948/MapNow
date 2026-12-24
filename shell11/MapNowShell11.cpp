// MapNow · Windows 11 기본 오른쪽 클릭 메뉴 (IExplorerCommand). 앱 신원 패키지(sparse package)로 등록되어
// '더 많은 옵션 표시' 를 누르지 않아도 첫 메뉴에 MapNow 가 나온다. 누르면 같은 폴더의 MapNow.exe 에 명령을 넘길 뿐이다.
//   파일 · 폴더:  MapNow › 복사할 곳 고르기… · 이동할 곳 고르기… · (폴더 하나 + 클립보드에 파일) 이 폴더에 붙여넣기
//   폴더 빈 곳:  MapNow 로 붙여넣기 (클립보드에 파일이 있을 때만)
// ZipNow 의 shell11 과 같은 방식.
#include <windows.h>
#include <shobjidl_core.h>
#include <shlwapi.h>
#include <wrl/module.h>
#include <wrl/implements.h>
#include <wrl/client.h>
#include <string>
#include <vector>
#pragma comment(lib, "shlwapi.lib")
#pragma comment(lib, "runtimeobject.lib")
using namespace Microsoft::WRL;

extern "C" IMAGE_DOS_HEADER __ImageBase;

static bool Ko() { return PRIMARYLANGID(GetUserDefaultUILanguage()) == LANG_KOREAN; }
static const wchar_t* L2(const wchar_t* ko, const wchar_t* en) { return Ko() ? ko : en; }

/// MapNow.exe: 이 DLL 이 든 폴더(…\shell11-<버전>\)의 위 폴더
static std::wstring ExePath()
{
    wchar_t p[MAX_PATH * 2]{};
    GetModuleFileNameW(reinterpret_cast<HMODULE>(&__ImageBase), p, ARRAYSIZE(p));
    PathRemoveFileSpecW(p);   // shell11-x
    PathRemoveFileSpecW(p);   // 설치 폴더
    return std::wstring(p) + L"\\SwiftHaul.exe";
}

static bool IsOneFolder(IShellItemArray* items)
{
    DWORD n = 0;
    if (!items || FAILED(items->GetCount(&n)) || n != 1) return false;
    ComPtr<IShellItem> it; SFGAOF a = 0;
    return SUCCEEDED(items->GetItemAt(0, &it)) && SUCCEEDED(it->GetAttributes(SFGAO_FOLDER | SFGAO_FILESYSTEM, &a)) && (a & SFGAO_FOLDER) && (a & SFGAO_FILESYSTEM);
}

static void Launch(const std::wstring& verb, IShellItemArray* items)
{
    std::vector<std::wstring> paths;
    DWORD n = 0;
    if (items && SUCCEEDED(items->GetCount(&n)))
        for (DWORD i = 0; i < n; i++)
        {
            ComPtr<IShellItem> it;
            if (FAILED(items->GetItemAt(i, &it))) continue;
            PWSTR s = nullptr;
            if (SUCCEEDED(it->GetDisplayName(SIGDN_FILESYSPATH, &s)) && s) { paths.emplace_back(s); CoTaskMemFree(s); }
        }
    if (paths.empty()) return;
    if (verb == L"--paste") paths.resize(1);   // 붙여넣기는 대상 폴더 하나
    // 명령줄 길이 한도(32K) 를 넘으면 나눠서 — MapNow 가 거의 동시에 뜬 프로세스들의 경로를 하나로 모은다
    std::wstring exe = ExePath(), head = L"\"" + exe + L"\" " + verb, cmd = head;
    auto run = [&](std::wstring& c)
    {
        STARTUPINFOW si{ sizeof(si) }; PROCESS_INFORMATION pi{};
        std::vector<wchar_t> buf(c.begin(), c.end()); buf.push_back(0);
        AllowSetForegroundWindow(ASFW_ANY);
        if (CreateProcessW(exe.c_str(), buf.data(), nullptr, nullptr, FALSE, 0, nullptr, nullptr, &si, &pi)) { CloseHandle(pi.hThread); CloseHandle(pi.hProcess); }
    };
    for (auto& p : paths)
    {
        std::wstring q = p; if (!q.empty() && q.back() == L'\\') q += L'\\';   // "C:\" → "C:\\" (따옴표 앞 역슬래시)
        std::wstring add = L" \"" + q + L"\"";
        if (cmd.size() + add.size() > 30000 && cmd.size() > head.size()) { run(cmd); cmd = head; }
        cmd += add;
    }
    if (cmd.size() > head.size()) run(cmd);
}

class Cmd : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IExplorerCommand, IObjectWithSite>
{
public:
    std::wstring Title, Verb;
    bool SepBefore = false;
    std::vector<ComPtr<IExplorerCommand>> Subs;
    ComPtr<IUnknown> Site;

    static ComPtr<Cmd> New(const wchar_t* title, const wchar_t* verb, bool sep = false)
    {
        auto c = Microsoft::WRL::Make<Cmd>(); c->Title = title; c->Verb = verb ? verb : L""; c->SepBefore = sep; return c;
    }

    IFACEMETHODIMP GetTitle(IShellItemArray*, PWSTR* name) override { return SHStrDupW(Title.c_str(), name); }
    IFACEMETHODIMP GetIcon(IShellItemArray*, PWSTR* icon) override { std::wstring s = ExePath() + L",0"; return SHStrDupW(s.c_str(), icon); }
    IFACEMETHODIMP GetToolTip(IShellItemArray*, PWSTR* tip) override { *tip = nullptr; return E_NOTIMPL; }
    IFACEMETHODIMP GetCanonicalName(GUID* g) override { *g = GUID_NULL; return S_OK; }
    bool NeedClip = false, OneFolder = false;
    IFACEMETHODIMP GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* s) override
    {
        *s = ECS_ENABLED;
        if (NeedClip && !IsClipboardFormatAvailable(CF_HDROP)) *s = ECS_HIDDEN;   // 복사 · 잘라 낸 파일이 없으면 숨김
        if (OneFolder && !IsOneFolder(items)) *s = ECS_HIDDEN;
        return S_OK;
    }
    IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override { if (!Verb.empty()) Launch(Verb, items); return S_OK; }
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* f) override
    {
        *f = !Subs.empty() ? ECF_HASSUBCOMMANDS : SepBefore ? ECF_SEPARATORBEFORE : ECF_DEFAULT;
        return S_OK;
    }
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** e) override;
    IFACEMETHODIMP SetSite(IUnknown* s) override { Site = s; return S_OK; }
    IFACEMETHODIMP GetSite(REFIID r, void** p) override { return Site ? Site.CopyTo(r, p) : E_FAIL; }
};

class Enum : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IEnumExplorerCommand>
{
public:
    std::vector<ComPtr<IExplorerCommand>> Items; ULONG Pos = 0;
    IFACEMETHODIMP Next(ULONG n, IExplorerCommand** out, ULONG* got) override
    {
        ULONG k = 0;
        for (; k < n && Pos < Items.size(); k++, Pos++) Items[Pos].CopyTo(&out[k]);
        if (got) *got = k;
        return k == n ? S_OK : S_FALSE;
    }
    IFACEMETHODIMP Skip(ULONG n) override { Pos = (ULONG)((Pos + n < Items.size()) ? Pos + n : Items.size()); return S_OK; }
    IFACEMETHODIMP Reset() override { Pos = 0; return S_OK; }
    IFACEMETHODIMP Clone(IEnumExplorerCommand** out) override { *out = nullptr; return E_NOTIMPL; }
};

IFACEMETHODIMP Cmd::EnumSubCommands(IEnumExplorerCommand** e)
{
    if (Subs.empty()) { *e = nullptr; return E_NOTIMPL; }
    auto en = Microsoft::WRL::Make<Enum>(); en->Items = Subs;
    return en.CopyTo(e);
}

/// 파일 · 폴더 메뉴 (MapNow ›)
class __declspec(uuid("b3a1c7e2-5d84-4f6a-9e21-7c3f0a8d4b19")) Root : public Cmd
{
public:
    Root()
    {
        Title = L"SwiftHaul";
        Subs.push_back(New(L2(L"복사할 곳 고르기…", L"Copy to…"), L"--copy-to"));
        Subs.push_back(New(L2(L"이동할 곳 고르기…", L"Move to…"), L"--move-to"));
        auto p = New(L2(L"이 폴더에 붙여넣기", L"Paste into this folder"), L"--paste", true);
        p->NeedClip = true; p->OneFolder = true;
        Subs.push_back(p);
    }
};

/// 폴더 빈 곳 메뉴 (MapNow 로 붙여넣기)
class __declspec(uuid("e7c2a9d4-1b36-4c85-a0f2-9d58e3b7c641")) Paste : public Cmd
{
public:
    Paste() { Title = L2(L"SwiftHaul 로 붙여넣기", L"Paste with SwiftHaul"); Verb = L"--paste"; NeedClip = true; }
};

CoCreatableClass(Root)
CoCreatableClass(Paste)

STDAPI DllGetActivationFactory(HSTRING id, IActivationFactory** f) { return Module<ModuleType::InProc>::GetModule().GetActivationFactory(id, f); }
STDAPI DllCanUnloadNow() { return Module<InProc>::GetModule().GetObjectCount() == 0 ? S_OK : S_FALSE; }
STDAPI DllGetClassObject(REFCLSID c, REFIID r, void** p) { return Module<InProc>::GetModule().GetClassObject(c, r, p); }
BOOL APIENTRY DllMain(HMODULE m, DWORD reason, LPVOID) { if (reason == DLL_PROCESS_ATTACH) DisableThreadLibraryCalls(m); return TRUE; }
