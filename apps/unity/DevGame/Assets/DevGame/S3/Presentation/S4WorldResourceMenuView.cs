using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using T=DevGame.Presentation.PresentationTheme;
namespace DevGame.S3.Presentation
{
    internal sealed class S4WorldResourceMenuView:IDisposable
    {
        internal sealed class Row {internal string Text;internal Action Click;internal bool Enabled=true;}
        readonly RectTransform root,list,items;readonly TextMeshProUGUI status;readonly TMP_FontAsset font;string signature="";
        internal bool IsOpen=>root.gameObject.activeSelf;
        internal S4WorldResourceMenuView(RectTransform canvas,TMP_FontAsset f,Action close,Action nearby)
        {
            font=f;root=T.Rect("WorldResources",canvas,Vector2.zero,Vector2.one,new Vector2(40,40),new Vector2(40,40));T.Panel(root,T.Back);
            var header=T.Rect("Header",root,new Vector2(0,1),Vector2.one,new Vector2(20,-92),new Vector2(20,20));T.Panel(header,T.Surface);
            T.Text(T.Rect("Title",header,Vector2.zero,Vector2.one,new Vector2(20,12),new Vector2(360,12)),font,"ОБЫСК И ВОДА",30);
            T.Button(T.Rect("Nearby",header,new Vector2(1,0),Vector2.one,new Vector2(-336,12),new Vector2(170,12)),font,"Источники рядом",nearby.Invoke);
            T.Button(T.Rect("Close",header,new Vector2(1,0),Vector2.one,new Vector2(-156,12),new Vector2(12,12)),font,"Закрыть",close.Invoke);
            var a=T.Rect("Sources",root,Vector2.zero,new Vector2(.5f,1),new Vector2(20,78),new Vector2(10,112));T.Panel(a,T.Surface);T.Scroll(a,out list);
            var b=T.Rect("Stock",root,new Vector2(.5f,0),Vector2.one,new Vector2(10,78),new Vector2(20,112));T.Panel(b,T.Surface);T.Scroll(b,out items);
            status=T.Text(T.Rect("Status",root,Vector2.zero,new Vector2(1,0),new Vector2(24,16),new Vector2(24,-66)),font,"",18);status.color=T.Muted;root.gameObject.SetActive(false);
        }
        internal void Show(){signature="";root.gameObject.SetActive(true);}internal void Close(){root.gameObject.SetActive(false);}
        internal void Render(string message,List<Row> sources,List<Row> stock,string versionToken)
        {
            status.text=message??"";string next=versionToken+"|"+string.Join("|",sources.ConvertAll(r=>r.Text+r.Enabled))+"/"+string.Join("|",stock.ConvertAll(r=>r.Text+r.Enabled));if(next==signature)return;signature=next;
            Clear(list);Clear(items);Paint(list,sources);Paint(items,stock);
        }
        void Paint(RectTransform area,List<Row> rows)
        {foreach(var r in rows)if(r.Click!=null){var b=T.Button(area,font,r.Text,r.Click.Invoke,r.Enabled);T.Height(b,68);}else{var t=T.Text(area,font,r.Text,20);t.color=T.Muted;T.Height(t,Mathf.Max(68,t.GetPreferredValues(r.Text,450,2000).y+20));}}
        static void Clear(Transform t){for(int i=t.childCount-1;i>=0;i--){var g=t.GetChild(i).gameObject;g.SetActive(false);UnityEngine.Object.Destroy(g);}}
        public void Dispose(){if(root!=null)UnityEngine.Object.Destroy(root.gameObject);}
    }
}
