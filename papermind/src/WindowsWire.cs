using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Threading;
using System.Threading.Tasks;
namespace PaperMind {
 // Use Windows' automatic proxy resolution and normal certificate validation.
 // Only anonymous connectivity checks can be repeated. Never replay signed translation requests.
 sealed class WindowsWire:HttpMessageHandler{
    const string Dll="winhttp.dll";
    sealed class H:SafeHandleZeroOrMinusOneIsInvalid{
      public H():base(true){}
      protected override bool ReleaseHandle(){return WinHttpCloseHandle(handle);}
    }
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Dll,SetLastError=true,CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern H WinHttpOpen(string agent,int access,string proxy,string bypass,int flags);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Dll,SetLastError=true,CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern H WinHttpConnect(H session,string host,ushort port,int reserved);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Dll,SetLastError=true,CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern H WinHttpOpenRequest(H connection,string method,string path,string version,string referer,IntPtr types,int flags);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Dll,SetLastError=true)]static extern bool WinHttpSetTimeouts(H session,int resolve,int connect,int send,int receive);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Dll,SetLastError=true)]static extern bool WinHttpSetOption(H request,int option,ref int value,int size);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Dll,SetLastError=true,CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool WinHttpSendRequest(H request,string headers,int headerLength,byte[] data,int dataLength,int total,UIntPtr context);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Dll,SetLastError=true)]static extern bool WinHttpReceiveResponse(H request,IntPtr reserved);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Dll,SetLastError=true,CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool WinHttpQueryHeaders(H request,int level,string name,ref int value,ref int length,IntPtr index);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Dll,SetLastError=true)]static extern bool WinHttpReadData(H request,byte[] data,int size,out int read);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Dll,SetLastError=true)]static extern bool WinHttpCloseHandle(IntPtr handle);
    static void Need(bool ok){
       if(ok)return;
       int code=Marshal.GetLastWin32Error();string note;
       switch(code){
         case 12002:note="连接超时";break;
         case 12007:note="无法解析域名，请检查 DNS";break;
         case 12029:note="无法连接服务器或系统代理";break;
         case 12030:case 12031:note="服务器或代理中断了连接";break;
         case 12166:case 12167:case 12178:case 12180:note="Windows 自动代理配置失败";break;
         case 12185:note="Windows 未提供连接所需的客户端证书凭据";break;
         case 12037:case 12038:case 12045:case 12157:case 12175:note="TLS 证书或安全连接验证失败，请核对系统时间、证书和网络";break;
         default:note="Windows 网络请求失败";break;
       }
       throw new CloudFailure(note+"（WinHTTP "+code+"）","winhttp_"+code);
    }
    // SafeHandles keep an in-flight native read alive when the UI cancels a request.
    sealed class Body:Stream{
       public H session,connection,request;
       long size;
       public override bool CanRead{get{return true;}}
       public override bool CanSeek{get{return false;}}
       public override bool CanWrite{get{return false;}}
       public override long Length{get{throw new NotSupportedException();}}
       public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
       public override void Flush(){}
       public override long Seek(long o,SeekOrigin s){throw new NotSupportedException();}
       public override void SetLength(long n){throw new NotSupportedException();}
       public override void Write(byte[] b,int o,int n){throw new NotSupportedException();}
       public override int Read(byte[] b,int o,int n){
          if(b==null||o<0||n<0||o>b.Length-n)throw new ArgumentException();
          if(n==0)return 0;
          int read;int count=Math.Min(n,32768);byte[] block=o==0?b:new byte[count];
          Need(WinHttpReadData(request,block,count,out read));
          if((size+=read)>16*1024*1024)throw new CloudFailure("回复过长，请缩短请求。");
          if(o!=0&&read>0)Buffer.BlockCopy(block,0,b,o,read);
          return read;
       }
       protected override void Dispose(bool disposing){
          if(disposing){if(request!=null)request.Dispose();if(connection!=null)connection.Dispose();if(session!=null)session.Dispose();}
          base.Dispose(disposing);
       }
    }
    static HttpResponseMessage Exchange(Uri uri,string method,string headers,byte[] bytes,CancellationToken token){
       token.ThrowIfCancellationRequested();var stream=new Body();
       try{
          bool tls=uri.Scheme=="https";
          if(!tls||uri.Port!=443||uri.UserInfo!=""||
             (uri.Host!="auth.openai.com"&&uri.Host!="api.openai.com"&&!Plan.IsYoudaoUrl(uri)))throw new CloudFailure("服务地址不在允许的范围内。");
          stream.session=WinHttpOpen("PaperMind/4.2.1",4,null,null,0);Need(!stream.session.IsInvalid);
          Need(WinHttpSetTimeouts(stream.session,10000,12000,20000,uri.Host=="api.openai.com"?90000:20000));
          stream.connection=WinHttpConnect(stream.session,uri.Host,(ushort)uri.Port,0);Need(!stream.connection.IsInvalid);
          stream.request=WinHttpOpenRequest(stream.connection,method,uri.PathAndQuery,null,null,IntPtr.Zero,0x00800000|0x00000100);
          Need(!stream.request.IsInvalid);
          int disable=1|2|4; // cookies, redirects and implicit authentication
          Need(WinHttpSetOption(stream.request,63,ref disable,4));
          token.ThrowIfCancellationRequested();
          int n=bytes==null?0:bytes.Length;
          Need(WinHttpSendRequest(stream.request,headers,headers.Length,bytes,n,n,UIntPtr.Zero));
          token.ThrowIfCancellationRequested();
          Need(WinHttpReceiveResponse(stream.request,IntPtr.Zero));
          token.ThrowIfCancellationRequested();
          int code=0,length=4;
          Need(WinHttpQueryHeaders(stream.request,19|0x20000000,null,ref code,ref length,IntPtr.Zero));
          var res=new HttpResponseMessage((HttpStatusCode)code){Content=new StreamContent(stream)};
          return res;
       }catch{stream.Dispose();throw;}
    }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token){
       string headers="Accept: "+(req.Headers.Accept.Count>0?req.Headers.Accept.ToString():"application/json")+"\nCache-Control: no-cache\n";
       if(req.Headers.Authorization!=null)headers+="Authorization: "+req.Headers.Authorization.ToString()+"\n";
       byte[] bytes=null;
       if(req.Content!=null){
          headers+="Content-Type: "+req.Content.Headers.ContentType.ToString()+"\n";
          bytes=await req.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
       }
       string method=req.Method.Method;var uri=req.RequestUri;
       var operation=Task.Run(()=>Exchange(uri,method,headers,bytes,token),token);
       var stop=new TaskCompletionSource<bool>();
       using(token.Register(()=>stop.TrySetResult(true))){
          if(await Task.WhenAny(operation,stop.Task).ConfigureAwait(false)!=operation){
             Discard(operation);throw new OperationCanceledException(token);
          }
          var result=await operation.ConfigureAwait(false);result.RequestMessage=req;return result;
       }
    }
    static async void Discard(Task<HttpResponseMessage> operation){
       try{using(var result=await operation.ConfigureAwait(false)){} }catch{}
    }
 }
}
