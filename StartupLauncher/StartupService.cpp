#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <wtsapi32.h>
#include <userenv.h>
#include <shlobj.h>
#include <string>
#include <vector>
#include <map>
#include <cwchar>
#include <aclapi.h>
#include <sddl.h>
#pragma comment(lib,"advapi32.lib")
#pragma comment(lib,"wtsapi32.lib")
#pragma comment(lib,"userenv.lib")
#pragma comment(lib,"shell32.lib")
#pragma comment(lib,"ole32.lib")
static constexpr wchar_t ServiceName[]=L"SingularityStartup";
static SERVICE_STATUS_HANDLE statusHandle;
static HANDLE stopEvent,wakeEvent;
struct Handle {HANDLE h=nullptr;~Handle(){if(h)CloseHandle(h);} Handle()=default;Handle(const Handle&)=delete;Handle& operator=(const Handle&)=delete;};
struct Revert {~Revert(){RevertToSelf();}};
struct Env {LPVOID p=nullptr;~Env(){if(p)DestroyEnvironmentBlock(p);}};
static void Report(const wchar_t* message,WORD type=EVENTLOG_INFORMATION_TYPE){
 HANDLE e=RegisterEventSourceW(nullptr,ServiceName);if(e){LPCWSTR s[]={message};ReportEventW(e,type,0,0,nullptr,1,0,s,nullptr);DeregisterEventSource(e);}
}
static void Status(DWORD state,DWORD error=0){SERVICE_STATUS s{};s.dwServiceType=SERVICE_WIN32_OWN_PROCESS;s.dwCurrentState=state;s.dwWin32ExitCode=error;s.dwControlsAccepted=state==SERVICE_RUNNING?SERVICE_ACCEPT_STOP|SERVICE_ACCEPT_SHUTDOWN|SERVICE_ACCEPT_SESSIONCHANGE:0;if(state==SERVICE_START_PENDING||state==SERVICE_STOP_PENDING){s.dwWaitHint=3000;s.dwCheckPoint=1;}SetServiceStatus(statusHandle,&s);}
static DWORD WINAPI Control(DWORD control,DWORD event,LPVOID,LPVOID){
 if(control==SERVICE_CONTROL_STOP||control==SERVICE_CONTROL_SHUTDOWN){Status(SERVICE_STOP_PENDING);SetEvent(stopEvent);}
 else if(control==SERVICE_CONTROL_SESSIONCHANGE&&(event==WTS_SESSION_LOGON||event==WTS_SESSION_LOGOFF||event==WTS_CONSOLE_CONNECT||event==WTS_REMOTE_CONNECT))SetEvent(wakeEvent);
 return NO_ERROR;
}
static bool Elevated(HANDLE token,bool& elevated){TOKEN_ELEVATION e{};DWORD n; if(!GetTokenInformation(token,TokenElevation,&e,sizeof(e),&n))return false;elevated=e.TokenIsElevated!=0;return true;}
static bool MediumOrLower(HANDLE token){
 DWORD n=0;GetTokenInformation(token,TokenIntegrityLevel,nullptr,0,&n);if(!n)return false;
 std::vector<BYTE> data(n);if(!GetTokenInformation(token,TokenIntegrityLevel,data.data(),n,&n))return false;
 auto sid=reinterpret_cast<TOKEN_MANDATORY_LABEL*>(data.data())->Label.Sid;
 return IsValidSid(sid)&&*GetSidSubAuthority(sid,*GetSidSubAuthorityCount(sid)-1)<=SECURITY_MANDATORY_MEDIUM_RID;
}
static bool OptIn(std::wstring& exe){
 HKEY cu=nullptr;if(RegOpenCurrentUser(KEY_READ,&cu)!=ERROR_SUCCESS)return false;
 wchar_t value[32768];DWORD bytes=sizeof(value),type=0;
 auto r=RegGetValueW(cu,L"Software\\Microsoft\\Windows\\CurrentVersion\\Run",L"SingularityInteractiveDesktop",RRF_RT_REG_SZ,&type,value,&bytes);
 bool allowed=false;
 if(r==ERROR_SUCCESS){
  std::wstring command(value);const std::wstring suffix=L"\" --startup";
  if(command.size()>suffix.size()+4&&command.front()==L'"'&&command.compare(command.size()-suffix.size(),suffix.size(),suffix)==0){
   std::wstring candidate=command.substr(1,command.size()-suffix.size()-1);
   auto slash=candidate.find_last_of(L'\\');
   if(candidate.size()>3&&((candidate[0]>=L'A'&&candidate[0]<=L'Z')||(candidate[0]>=L'a'&&candidate[0]<=L'z'))&&candidate[1]==L':'&&candidate[2]==L'\\'&&candidate.find(L'"')==std::wstring::npos&&slash!=std::wstring::npos&&_wcsicmp(candidate.substr(slash+1).c_str(),L"SingularityDesktop.exe")==0){
    wchar_t drive[]={candidate[0],L':',L'\\',0};
    if(GetDriveTypeW(drive)==DRIVE_FIXED){exe=candidate;allowed=true;}
   }
  }
 }
 BYTE approval[64]{};bytes=sizeof(approval);
 r=RegGetValueW(cu,L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run",L"SingularityInteractiveDesktop",RRF_RT_REG_BINARY,&type,approval,&bytes);
 if(r!=ERROR_FILE_NOT_FOUND&&(r!=ERROR_SUCCESS||!bytes||(approval[0]!=2&&approval[0]!=6)))allowed=false;
 RegCloseKey(cu);return allowed;
}
struct Logon {DWORD session;LUID id;};
static std::map<DWORD,LUID> launched;
static bool Same(LUID a,LUID b){return a.LowPart==b.LowPart&&a.HighPart==b.HighPart;}
static void TrySession(DWORD session){
 if(session==0||session==0xffffffff)return;
 Handle original,limited;
 if(!WTSQueryUserToken(session,&original.h))return;
 HANDLE token=original.h;bool elevated=false;
 if(!Elevated(token,elevated))return;
 if(elevated){TOKEN_LINKED_TOKEN linked{};DWORD n;if(!GetTokenInformation(token,TokenLinkedToken,&linked,sizeof(linked),&n))return;limited.h=linked.LinkedToken;token=limited.h;if(!Elevated(token,elevated)||elevated)return;}
 if(!MediumOrLower(token))return;
 TOKEN_STATISTICS stats{};DWORD n=0;if(!GetTokenInformation(token,TokenStatistics,&stats,sizeof(stats),&n))return;
 DWORD actual=0;if(!GetTokenInformation(token,TokenSessionId,&actual,sizeof(actual),&n)||actual!=session)return;
 auto existing=launched.find(session);if(existing!=launched.end()&&Same(existing->second,stats.AuthenticationId))return;
 Env env;if(!CreateEnvironmentBlock(&env.p,token,FALSE))return;
 // Resolve and access all per-user data only under the non-elevated user's token.
 if(!ImpersonateLoggedOnUser(token))return;
 Revert revert;
 PWSTR local=nullptr;if(FAILED(SHGetKnownFolderPath(FOLDERID_LocalAppData,KF_FLAG_DONT_VERIFY,token,&local)))return;
 std::wstring dir(local);CoTaskMemFree(local);dir+=L"\\Programs\\Singularity Interactive Desktop";
 std::wstring exe=dir+L"\\SingularityDesktop.exe";
 if(!OptIn(exe))return;dir=exe.substr(0,exe.find_last_of(L'\\'));
 DWORD attrs=GetFileAttributesW(exe.c_str());if(attrs==INVALID_FILE_ATTRIBUTES||(attrs&FILE_ATTRIBUTE_DIRECTORY))return;
 std::wstring args=L"\""+exe+L"\" --startup";
 STARTUPINFOW si{};si.cb=sizeof(si);wchar_t desktop[]=L"winsta0\\default";si.lpDesktop=desktop;
 PROCESS_INFORMATION pi{};
 // No handle inheritance, shell interpreter, SYSTEM process, or arbitrary arguments.
 if(CreateProcessAsUserW(token,exe.c_str(),args.data(),nullptr,nullptr,FALSE,CREATE_UNICODE_ENVIRONMENT,env.p,dir.c_str(),&si,&pi)){
  CloseHandle(pi.hThread);CloseHandle(pi.hProcess);launched[session]=stats.AuthenticationId;
  RevertToSelf();Report(L"Singularity startup launched with a non-elevated interactive user token.");
 }
}
static void Scan(){
 PWTS_SESSION_INFOW sessions=nullptr;DWORD count=0;
 if(WTSEnumerateSessionsW(WTS_CURRENT_SERVER_HANDLE,0,1,&sessions,&count)){
  for(DWORD i=0;i<count;i++){if(WaitForSingleObject(stopEvent,0)==WAIT_OBJECT_0)break;auto& s=sessions[i];if(s.State==WTSActive||s.State==WTSConnected)TrySession(s.SessionId);}
  WTSFreeMemory(sessions);
 }
}
static void WINAPI ServiceMain(DWORD,LPWSTR*){
 statusHandle=RegisterServiceCtrlHandlerExW(ServiceName,Control,nullptr);if(!statusHandle)return;
 Status(SERVICE_START_PENDING);
 stopEvent=CreateEventW(nullptr,TRUE,FALSE,nullptr);wakeEvent=CreateEventW(nullptr,FALSE,FALSE,nullptr);
 if(!stopEvent||!wakeEvent){Status(SERVICE_STOPPED,GetLastError());return;}
 Status(SERVICE_RUNNING);Report(L"Singularity high-priority startup service ready.");
 HANDLE events[]={stopEvent,wakeEvent};ULONGLONG until=GetTickCount64()+30000;
 for(;;){
  Scan();DWORD delay=GetTickCount64()<until?250:INFINITE;
  DWORD r=WaitForMultipleObjects(2,events,FALSE,delay);if(r==WAIT_OBJECT_0||r==WAIT_FAILED)break;if(r==WAIT_OBJECT_0+1)until=GetTickCount64()+30000;
 }
 CloseHandle(wakeEvent);CloseHandle(stopEvent);Status(SERVICE_STOPPED);
}
struct ScHandle {SC_HANDLE h=nullptr;~ScHandle(){if(h)CloseServiceHandle(h);}};
struct LocalMem {HLOCAL p=nullptr;~LocalMem(){if(p)LocalFree(p);}};
static bool TrustedSid(PSID sid){return sid&&(IsWellKnownSid(sid,WinLocalSystemSid)||IsWellKnownSid(sid,WinBuiltinAdministratorsSid));}
static bool ProtectedPath(const std::wstring& path,bool directory){
 DWORD attrs=GetFileAttributesW(path.c_str());
 if(attrs==INVALID_FILE_ATTRIBUTES||(attrs&FILE_ATTRIBUTE_REPARSE_POINT)||bool(attrs&FILE_ATTRIBUTE_DIRECTORY)!=directory)return false;
 PSID owner=nullptr;PACL acl=nullptr;PSECURITY_DESCRIPTOR sd=nullptr;
 DWORD r=GetNamedSecurityInfoW(const_cast<LPWSTR>(path.c_str()),SE_FILE_OBJECT,OWNER_SECURITY_INFORMATION|DACL_SECURITY_INFORMATION,&owner,nullptr,&acl,nullptr,&sd);
 LocalMem freeSd;freeSd.p=sd;
 if(r!=ERROR_SUCCESS||!TrustedSid(owner)||!acl)return false;
 constexpr DWORD writeMask=FILE_WRITE_DATA|FILE_APPEND_DATA|FILE_WRITE_EA|FILE_WRITE_ATTRIBUTES|FILE_DELETE_CHILD|DELETE|WRITE_DAC|WRITE_OWNER|GENERIC_WRITE|GENERIC_ALL;
 for(DWORD i=0;i<acl->AceCount;i++){void* ace=nullptr;if(!GetAce(acl,i,&ace))return false;auto header=static_cast<ACE_HEADER*>(ace);
  if(header->AceType==ACCESS_ALLOWED_ACE_TYPE){auto a=static_cast<ACCESS_ALLOWED_ACE*>(ace);if(!TrustedSid(&a->SidStart)&&(a->Mask&writeMask))return false;}
  else if(header->AceType!=ACCESS_DENIED_ACE_TYPE)return false;
 }
 return true;
}
static bool WaitState(SC_HANDLE service,DWORD state){
 ULONGLONG end=GetTickCount64()+15000;SERVICE_STATUS_PROCESS s{};DWORD n;
 do{if(!QueryServiceStatusEx(service,SC_STATUS_PROCESS_INFO,reinterpret_cast<BYTE*>(&s),sizeof(s),&n))return false;if(s.dwCurrentState==state)return true;Sleep(100);}while(GetTickCount64()<end);
 return false;
}
static bool Stop(SC_HANDLE s){
 SERVICE_STATUS state{};if(!QueryServiceStatus(s,&state))return false;if(state.dwCurrentState==SERVICE_STOPPED)return true;
 if(state.dwCurrentState!=SERVICE_STOP_PENDING&&!ControlService(s,SERVICE_CONTROL_STOP,&state))return false;
 return WaitState(s,SERVICE_STOPPED);
}
static bool MatchesService(SC_HANDLE service,const std::wstring& exe){
 DWORD n=0;QueryServiceConfigW(service,nullptr,0,&n);if(!n)return false;std::vector<BYTE> b(n);
 auto q=reinterpret_cast<QUERY_SERVICE_CONFIGW*>(b.data());
 return QueryServiceConfigW(service,q,n,&n)&&q->dwServiceType==SERVICE_WIN32_OWN_PROCESS&&q->lpServiceStartName&&_wcsicmp(q->lpServiceStartName,L"LocalSystem")==0&&q->lpBinaryPathName&&_wcsicmp(q->lpBinaryPathName,(L"\""+exe+L"\"").c_str())==0;
}
static int CheckService(){
 PWSTR pf=nullptr;if(FAILED(SHGetKnownFolderPath(FOLDERID_ProgramFilesX64,0,nullptr,&pf)))return ERROR_PATH_NOT_FOUND;
 std::wstring dir(pf);CoTaskMemFree(pf);dir+=L"\\Singularity Startup";auto exe=dir+L"\\SingularityStartup.exe";
 if(!ProtectedPath(dir,true)||!ProtectedPath(exe,false))return ERROR_ACCESS_DENIED;
 ScHandle scm;scm.h=OpenSCManagerW(nullptr,nullptr,SC_MANAGER_CONNECT);if(!scm.h)return static_cast<int>(GetLastError());
 ScHandle svc;svc.h=OpenServiceW(scm.h,ServiceName,SERVICE_QUERY_CONFIG|SERVICE_QUERY_STATUS);
 if(!svc.h||!MatchesService(svc.h,exe))return ERROR_INVALID_DATA;
 DWORD n=0;QueryServiceConfigW(svc.h,nullptr,0,&n);if(!n)return ERROR_INVALID_DATA;
 std::vector<BYTE> b(n);auto q=reinterpret_cast<QUERY_SERVICE_CONFIGW*>(b.data());SERVICE_STATUS s{};
 return QueryServiceConfigW(svc.h,q,n,&n)&&q->dwStartType==SERVICE_AUTO_START&&QueryServiceStatus(svc.h,&s)&&s.dwCurrentState==SERVICE_RUNNING?0:ERROR_SERVICE_NOT_ACTIVE;
}
static int Manage(bool remove){
 Handle token;bool elevated=false;
 if(!OpenProcessToken(GetCurrentProcess(),TOKEN_QUERY,&token.h)||!Elevated(token.h,elevated)||!elevated)return ERROR_ELEVATION_REQUIRED;
 PWSTR pf=nullptr;if(FAILED(SHGetKnownFolderPath(FOLDERID_ProgramFilesX64,0,nullptr,&pf)))return ERROR_PATH_NOT_FOUND;
 std::wstring dir(pf);CoTaskMemFree(pf);dir+=L"\\Singularity Startup";auto exe=dir+L"\\SingularityStartup.exe";
 ScHandle scm;scm.h=OpenSCManagerW(nullptr,nullptr,SC_MANAGER_CONNECT|SC_MANAGER_CREATE_SERVICE);if(!scm.h)return static_cast<int>(GetLastError());
 ScHandle svc;svc.h=OpenServiceW(scm.h,ServiceName,SERVICE_QUERY_CONFIG|SERVICE_QUERY_STATUS|SERVICE_START|SERVICE_STOP|SERVICE_CHANGE_CONFIG|DELETE);
 if(!svc.h&&GetLastError()!=ERROR_SERVICE_DOES_NOT_EXIST)return static_cast<int>(GetLastError());
 if(svc.h&&!MatchesService(svc.h,exe))return ERROR_INVALID_DATA;
 if(remove){
  if(svc.h&&(!Stop(svc.h)||!DeleteService(svc.h)))return ERROR_SERVICE_CANNOT_ACCEPT_CTRL;
  if(GetFileAttributesW(dir.c_str())!=INVALID_FILE_ATTRIBUTES){
   if(!ProtectedPath(dir,true))return ERROR_ACCESS_DENIED;
   if(GetFileAttributesW(exe.c_str())!=INVALID_FILE_ATTRIBUTES){if(!ProtectedPath(exe,false))return ERROR_ACCESS_DENIED;if(!DeleteFileW(exe.c_str())){auto retired=dir+L"\\retired-"+std::to_wstring(GetCurrentProcessId())+L".exe";if(!MoveFileExW(exe.c_str(),retired.c_str(),MOVEFILE_WRITE_THROUGH)||!MoveFileExW(retired.c_str(),nullptr,MOVEFILE_DELAY_UNTIL_REBOOT))return ERROR_ACCESS_DENIED;}}
   // The running removal helper may itself be scheduled for deletion at reboot.
   // Windows only removes the directory if it is empty after pending file removals.
   if(!RemoveDirectoryW(dir.c_str())){
    DWORD failure=GetLastError();
    if(failure!=ERROR_DIR_NOT_EMPTY&&failure!=ERROR_SHARING_VIOLATION&&failure!=ERROR_ACCESS_DENIED)
     return static_cast<int>(failure);
    if(!MoveFileExW(dir.c_str(),nullptr,MOVEFILE_DELAY_UNTIL_REBOOT))
     return static_cast<int>(GetLastError());
   }
  }return 0;
 }
 if(GetFileAttributesW(dir.c_str())==INVALID_FILE_ATTRIBUTES){
  PSECURITY_DESCRIPTOR sd=nullptr;
  if(!ConvertStringSecurityDescriptorToSecurityDescriptorW(L"O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;GRGX;;;BU)",SDDL_REVISION_1,&sd,nullptr))return ERROR_ACCESS_DENIED;
  LocalMem mem;mem.p=sd;SECURITY_ATTRIBUTES sa{sizeof(sa),sd,FALSE};
  if(!CreateDirectoryW(dir.c_str(),&sa))return static_cast<int>(GetLastError());
 }
 if(!ProtectedPath(dir,true))return ERROR_ACCESS_DENIED;
 bool old=GetFileAttributesW(exe.c_str())!=INVALID_FILE_ATTRIBUTES;
 if(old&&!ProtectedPath(exe,false))return ERROR_ACCESS_DENIED;
 HRSRC resource=FindResourceW(nullptr,MAKEINTRESOURCEW(101),RT_RCDATA);if(!resource)return ERROR_RESOURCE_DATA_NOT_FOUND;
 DWORD bytes=SizeofResource(nullptr,resource);HGLOBAL loaded=LoadResource(nullptr,resource);const void* data=loaded?LockResource(loaded):nullptr;
 if(!data||bytes<4096||bytes>4*1024*1024)return ERROR_INVALID_DATA;
 std::wstring fresh=dir+L"\\startup-new-"+std::to_wstring(GetCurrentProcessId())+L".exe",backup=dir+L"\\startup-old-"+std::to_wstring(GetCurrentProcessId())+L".exe";
 {
  Handle output;output.h=CreateFileW(fresh.c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr);
  if(output.h==INVALID_HANDLE_VALUE){output.h=nullptr;return static_cast<int>(GetLastError());}
  DWORD written=0;if(!WriteFile(output.h,data,bytes,&written,nullptr)||written!=bytes||!FlushFileBuffers(output.h)){CloseHandle(output.h);output.h=nullptr;DeleteFileW(fresh.c_str());return ERROR_WRITE_FAULT;}
 }
 // Explicitly reset the new file ACL and owner.
 PSECURITY_DESCRIPTOR sd=nullptr;if(!ConvertStringSecurityDescriptorToSecurityDescriptorW(L"O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;BU)",SDDL_REVISION_1,&sd,nullptr)){DeleteFileW(fresh.c_str());return ERROR_ACCESS_DENIED;}
 LocalMem mem;mem.p=sd;
 if(!SetFileSecurityW(fresh.c_str(),OWNER_SECURITY_INFORMATION|DACL_SECURITY_INFORMATION|PROTECTED_DACL_SECURITY_INFORMATION,sd)||!ProtectedPath(fresh,false)){DeleteFileW(fresh.c_str());return ERROR_ACCESS_DENIED;}
 bool created=false;
 if(svc.h&&!Stop(svc.h)){DeleteFileW(fresh.c_str());return ERROR_SERVICE_CANNOT_ACCEPT_CTRL;}
 if(old&&!MoveFileExW(exe.c_str(),backup.c_str(),MOVEFILE_WRITE_THROUGH)){DeleteFileW(fresh.c_str());if(svc.h)StartServiceW(svc.h,0,nullptr);return ERROR_ACCESS_DENIED;}
 if(!MoveFileExW(fresh.c_str(),exe.c_str(),MOVEFILE_WRITE_THROUGH)){
  if(old)MoveFileExW(backup.c_str(),exe.c_str(),MOVEFILE_WRITE_THROUGH);if(svc.h)StartServiceW(svc.h,0,nullptr);DeleteFileW(fresh.c_str());return ERROR_ACCESS_DENIED;
 }
 if(!svc.h){svc.h=CreateServiceW(scm.h,ServiceName,L"Singularity High-Priority Startup",SERVICE_ALL_ACCESS,SERVICE_WIN32_OWN_PROCESS,SERVICE_AUTO_START,SERVICE_ERROR_NORMAL,(L"\""+exe+L"\"").c_str(),nullptr,nullptr,nullptr,nullptr,nullptr);created=svc.h!=nullptr;}
 bool ok=svc.h&&ChangeServiceConfigW(svc.h,SERVICE_NO_CHANGE,SERVICE_AUTO_START,SERVICE_NO_CHANGE,nullptr,nullptr,nullptr,nullptr,nullptr,nullptr,nullptr)&&StartServiceW(svc.h,0,nullptr)&&WaitState(svc.h,SERVICE_RUNNING);
 if(!ok){
  if(svc.h)Stop(svc.h);
  if(created)DeleteService(svc.h);
  DeleteFileW(exe.c_str());if(old)MoveFileExW(backup.c_str(),exe.c_str(),MOVEFILE_WRITE_THROUGH);
  if(svc.h&&!created&&old)StartServiceW(svc.h,0,nullptr);
  return ERROR_SERVICE_NOT_ACTIVE;
 }
 if(old)DeleteFileW(backup.c_str());
 return 0;
}
int wmain(int argc,wchar_t** argv){
 if(argc==2&&wcscmp(argv[1],L"--self-test")==0){bool elevated=false;Handle h;if(!OpenProcessToken(GetCurrentProcess(),TOKEN_QUERY,&h.h)||!Elevated(h.h,elevated))return 2;wprintf(L"token policy: elevated=%d medium-or-lower=%d\n",elevated,MediumOrLower(h.h));return 0;}
 SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32);
 if(argc==2&&wcscmp(argv[1],L"--status")==0)return CheckService();
 if(argc==2&&wcscmp(argv[1],L"--install")==0)return Manage(false);
 if(argc==2&&wcscmp(argv[1],L"--remove")==0)return Manage(true);
 SERVICE_TABLE_ENTRYW table[]={{const_cast<LPWSTR>(ServiceName),ServiceMain},{nullptr,nullptr}};
 return StartServiceCtrlDispatcherW(table)?0:(int)GetLastError();
}
