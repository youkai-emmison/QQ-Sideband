using System;

using System.Collections.Generic;
using System.Linq;
namespace Sideband {
internal static class Tests {
    static void Assert(bool ok,string title) {
        if(!ok)throw new Exception(title);
        Console.WriteLine("PASS "+title);
    }
    public static int Run(){
        var c=new Changes();
        Row Test(string msg,string badge="1条未读")=>new Row{Name="test",Preview=msg,Badge=badge,Time=DateTime.Now.ToString("HH:mm")};
        int Count(params Row[] rs)=>c.Update(rs.ToList()).Count;
        Assert(Count(Test("old"))==0,"ignore existing");
        Assert(Count(Test("new"))==1,"show incoming");
        Assert(Count(Test("new"))==0,"deduplicate");
        Assert(Count(Test("new","2条未读"))==1,"repeated message");
        Assert(Count(Test("read",""))==0,"ignore read");
        Assert(Count(Test("one"),Test("two"))==0,"duplicate names");
        var s=new Session();s.Add("hello");s.Activity=DateTime.UtcNow.AddSeconds(-61);
        Assert(s.Expired,"60 s timeout");s.Draft="typing";
        Assert(!s.Expired,"keep draft");
        var selected=Test("I sent this","");
        selected.Selected=true;
        Assert(Count(selected)==0,"ignore own preview");
        selected.Incoming=true;selected.Preview="received";
        Assert(Count(selected)==1,"receive follow-up");
        var next=Test("archived message");next.Time="昨天";
        Assert(Count(next)==0,"discard old message");
        c.Reset();
        Assert(Count(Test("reset"))==0,"baseline on resume");
        var counts=QQ.Windows().Select(h=>QQ.Read(h).Count).ToList();
        Console.WriteLine("QQ readable rows = "+counts.Sum());
        return 0;
    }
}
}
