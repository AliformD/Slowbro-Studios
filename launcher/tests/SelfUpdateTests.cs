using System.IO.Compression; using System.Security.Cryptography; using System;using System.IO;using System.Linq;using System.Collections.Generic;
class T{ static int bad; static void Ok(string n,bool b){Console.WriteLine((b?"PASS ":"FAIL ")+n); if(!b)bad++;}
static bool Throws(Action a){try{a();return false;}catch(Exception e){Console.WriteLine("   -> "+e.Message);return true;}}
static string Hash(string d)=>string.Join("|",Directory.EnumerateFiles(d,"*",SearchOption.AllDirectories).Order().Select(f=>f+Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))));
static void Zip(string p,params (string n,string c)[] fs){File.Delete(p);using var z=ZipFile.Open(p,ZipArchiveMode.Create);foreach(var(n,c)in fs){using var w=new StreamWriter(z.CreateEntry(n).Open());w.Write(c);}}
static void Main(string[] a){
 var v=new Version(0,1,1); var live=File.ReadAllText(a[0]);
 Ok("live: 0.1.1 sees 0.1.2",SelfUpdate.Pick(live,v)?.Version==new Version(0,1,2)); Console.WriteLine(SelfUpdate.Pick(live,v));
 Ok("live: 0.1.2 sees nothing",SelfUpdate.Pick(live,new Version(0,1,2))==null);
 string R(string t,string pre="false",string asset="Slowbro-Studios-Windows-x64.zip",string dig="\"sha256:"+"ab12"+"\"")=>$"{{\"tag_name\":\"{t}\",\"draft\":false,\"prerelease\":{pre},\"assets\":[{{\"name\":\"{asset}\",\"size\":5,\"digest\":{dig}}}]}}";
 string h="\"sha256:"+new string('a',64)+"\"";
 Ok("game release marked latest ignored",SelfUpdate.Pick("["+R("gem-beta-2",dig:h)+","+R("v0.1.3",dig:h)+"]",v)!.Version==new Version(0,1,3));
 Ok("0.1.10 beats 0.1.9",SelfUpdate.Pick("["+R("v0.1.9",dig:h)+","+R("v0.1.10",dig:h)+"]",v)!.Version==new Version(0,1,10));
 Ok("prerelease / no digest / no zip ignored",SelfUpdate.Pick("["+R("v9.0.0","true",dig:h)+","+R("v8.0.0",dig:"null")+","+R("v7.0.0",asset:"x.zip",dig:h)+"]",v)==null);
 var home=Directory.CreateTempSubdirectory("home").FullName; string P(string s)=>Path.Combine(home,s);
 Ok("fresh install has nothing to confirm",!Throws(()=>SelfUpdate.Confirm(home)));
 foreach(var d in new[]{"Library/gh-1/v1","Saves/gh-1","Backdrops","Updates"})Directory.CreateDirectory(P(d));
 File.WriteAllText(P("Library/gh-1/v1/index.html"),"game");File.WriteAllText(P("Saves/gh-1/save.json"),"save");File.WriteAllText(P("studio-settings.json"),"set");File.WriteAllText(P("favorites.txt"),"fav");File.WriteAllText(P("catalog.cache.json"),"cache");
 File.WriteAllText(P(SelfUpdate.ExeName),"OLD");File.WriteAllText(P("catalog.json"),"oldcat");File.WriteAllText(P("Backdrops/a.png"),"olda");File.WriteAllText(P("Backdrops/mine.png"),"mine");
 string user()=>Hash(P("Library"))+Hash(P("Saves"))+File.ReadAllText(P("studio-settings.json"))+File.ReadAllText(P("favorites.txt"))+File.ReadAllText(P("catalog.cache.json"))+File.ReadAllText(P("Backdrops/mine.png")); var u0=user();
 var zip=P("Updates/t.zip"); string st()=>P("Updates/s"+Guid.NewGuid());
 (string,string)[] good={("Slowbro Studios/"+SelfUpdate.ExeName,"NEW"),("Slowbro Studios/catalog.json","newcat"),("Slowbro Studios/Backdrops/a.png","newa"),("Slowbro Studios/Backdrops/b.png","newb")};
 foreach(var evil in new[]{"Slowbro Studios/Saves/gh-1/save.json","Slowbro Studios/Library/x","Slowbro Studios/studio-settings.json","../evil.exe","Slowbro Studios/../../x.png","Slowbro Studios\\Saves\\x"}){Zip(zip,good.Append((evil,"x")).ToArray());Ok("rejects "+evil,Throws(()=>SelfUpdate.Unpack(zip,st())));}
 Zip(zip,good[1]);Ok("rejects missing exe",Throws(()=>SelfUpdate.Unpack(zip,st())));
 Ok("bad hash rejected",Throws(()=>SelfUpdate.VerifyHash(zip,new string('0',64))));
 Zip(zip,good); var s=st();SelfUpdate.Unpack(zip,s);SelfUpdate.Install(s,home);
 Ok("installed",File.ReadAllText(P(SelfUpdate.ExeName))=="NEW"&&File.ReadAllText(P("catalog.json"))=="newcat"&&File.ReadAllText(P("Backdrops/a.png"))=="newa"&&File.Exists(P("Backdrops/b.png")));
 Ok("user files untouched",user()==u0);
 Ok("restore after bad start",SelfUpdate.Restore(home)&&File.ReadAllText(P(SelfUpdate.ExeName))=="OLD"&&File.ReadAllText(P("catalog.json"))=="oldcat"&&File.ReadAllText(P("Backdrops/a.png"))=="olda"&&user()==u0);
 Ok("no restore without marker",!SelfUpdate.Restore(home));
 s=st();SelfUpdate.Unpack(zip,s); File.Delete(P("catalog.json")); Directory.CreateDirectory(P("catalog.json")); // blocks one move mid-way
 Ok("mid-install failure reported",Throws(()=>SelfUpdate.Install(s,home)));Ok("mid-install rolled back",File.ReadAllText(P(SelfUpdate.ExeName))=="OLD"&&File.ReadAllText(P("Backdrops/a.png"))=="olda"&&user()==u0);
 Directory.Delete(P("catalog.json")); File.WriteAllText(P("catalog.json"),"oldcat");
 s=st();SelfUpdate.Unpack(zip,s);SelfUpdate.Install(s,home);SelfUpdate.Confirm(home);Ok("confirmed, stays new",!SelfUpdate.Restore(home)&&File.ReadAllText(P(SelfUpdate.ExeName))=="NEW");
 Console.WriteLine(bad+" failed");Environment.Exit(bad);
}}
