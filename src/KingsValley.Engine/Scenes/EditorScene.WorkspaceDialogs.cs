#nullable enable
using System;
using System.IO;
using System.Linq;
using KingsValley.Core.Stages;
using KingsValley.Engine.Assets;
using Microsoft.Xna.Framework;

namespace KingsValley.Engine.Scenes;

public partial class EditorScene
{
    private sealed partial class EditorRenderer
    {
        private sealed partial class Workspace
        {
            private void DrawModal()
            {
                _buttons.Clear();
                Box(new(0,0,_size.X,_size.Y),new Color(0,0,0,210));
                int width=Math.Min(_size.X-48,_modal=="properties"?460:_modal=="templates"?1040:840);
                int height=Math.Min(_size.Y-60,_modal=="properties"?660:_modal=="templates"?760:_modal is "slots" or "help"?490:280);
                var panel=new Rectangle((_size.X-width)/2,(_size.Y-height)/2,width,height);
                Box(panel,Border);Box(new(panel.X+1,panel.Y+1,panel.Width-2,panel.Height-2),Panel);
                int x=panel.X+24,y=panel.Y+20;
                switch(_modal)
                {
                    case "confirm":
                        Label("Save your changes?",new(x,y,width-48,35),25,Gold);
                        Label("This level has unsaved changes. Save it before continuing, or discard this copy.",new(x,y+58,width-48,74),19);
                        Button("Save and Continue",new(x,panel.Bottom-67,185,40),()=>
                        {
                            if(!SaveExternal(false))return;
                            var action=_pending;_pending=null;_modal=null;action?.Invoke();_rebuild=true;
                        });
                        Button("Discard",new(x+199,panel.Bottom-67,100,40),()=>
                        {
                            var action=_pending;_pending=null;_modal=null;DeleteRecovery();action?.Invoke();_rebuild=true;
                        });break;
                    case "replace-slot":
                        Label("Replace saved slot?",new(x,y,width-48,35),25,Gold);
                        Label(_message,new(x,y+58,width-48,75),19);
                        Button("Replace",new(x,panel.Bottom-67,145,40),()=>{var action=_pending;_pending=null;_modal=null;action?.Invoke();_rebuild=true;});break;
                    case "delete-room":
                        Label("Delete this room?",new(x,y,width-48,35),25,Gold);
                        Label(_message,new(x,y+58,width-48,75),19);
                        Button("Delete",new(x,panel.Bottom-67,145,40),()=>{var action=_pending;_pending=null;_modal=null;action?.Invoke();_rebuild=true;});break;
                    case "test-issues":
                        Label("This level cannot be completed yet",new(x,y,width-48,35),25,Gold);
                        Label(_message,new(x,y+58,width-48,75),19);
                        Button("Show problem",new(x,panel.Bottom-67,160,40),()=>{_modal=null;NextIssue(restart:true);});
                        Button("Test anyway",new(x+174,panel.Bottom-67,140,40),()=>{_modal=null;_rebuild=true;Test();});break;
                    case "help": DrawHelp(panel);break;
                    case "error":
                        Label("Unable to complete the action",new(x,y,width-48,40),24,Gold);
                        Label(_message,new(x,y+59,width-48,112),18);break;
                    case "recovery":
                        Label("Recover your last editing session?",new(x,y,width-48,40),24,Gold);
                        Label("A recovery copy is available. Restore it to continue editing, or start with the current game stage.",new(x,y+58,width-48,84),18);
                        Button("Restore recovery",new(x,panel.Bottom-67,180,40),()=>LoadDocument(LevelDocument.Load(RecoveryPath,RomContent.Variant),null,false));
                        Button("Start fresh",new(x+194,panel.Bottom-67,120,40),()=>{DeleteRecovery();_modal=null;_rebuild=true;});break;
                    case "templates": DrawTemplates(panel);break;
                    case "slots": DrawSlots(panel);break;
                    case "properties": DrawProperties(new(panel.X,panel.Y+2,panel.Width,panel.Height-38));break;
                }
                if(_modal!="recovery")
                    Button(_modal is "confirm" or "delete-room" or "test-issues"?"Cancel":"Close",new(panel.Right-106,panel.Bottom-58,82,34),()=>{_modal=null;_pending=null;_rebuild=true;});
            }

            private bool _templateCards, _templateLarge;
            private int _templatePage;
            /// <summary>Cards per row and per page: Large shows two stages at a time so tall multi-room stages stay readable.</summary>
            private int CardColumns => _templateLarge ? 2 : 4;
            private int CardRows => _templateLarge ? 1 : 3;

            /// <summary>Switches the browser view, keeping the first stage of the current page in view.</summary>
            private void SetTemplateView(bool cards, bool large)
            {
                int first = _templateCards ? _templatePage * CardColumns * CardRows : 0;
                _templateCards = cards; _templateLarge = large;
                _templatePage = first / (CardColumns * CardRows);
                _rebuild = true;
            }

            /// <summary>The From Game browser: a compact grid of every stage, or pages of large cards with details.</summary>
            private void DrawTemplates(Rectangle panel)
            {
                int x=panel.X+24,y=panel.Y+20,width=panel.Width-48;
                Label("From Game",new(x,y,width,34),25,Gold);
                Label("Open a stage as an editable copy. Game stages remain unchanged.",new(x,y+43,width-336,30),17,Muted);
                Button("Grid",new(panel.Right-336,y+40,100,32),()=>SetTemplateView(false,false),!_templateCards,diagnosticName:"templates.grid");
                Button("Cards",new(panel.Right-230,y+40,100,32),()=>SetTemplateView(true,false),_templateCards&&!_templateLarge,diagnosticName:"templates.cards");
                Button("Large",new(panel.Right-124,y+40,100,32),()=>SetTemplateView(true,true),_templateLarge,diagnosticName:"templates.large");
                var sources=EditorTemplateCatalog.Available();
                if(sources.Count==0){Label("Extract a supported cartridge first.",new(x,y+100,width,60),20);return;}
                _templateSource=Math.Clamp(_templateSource,0,sources.Count-1);
                for(int i=0;i<sources.Count;i++)
                {
                    int index=i,tabWidth=(width-12)/sources.Count;
                    Button(sources[i].Label,new(x+i*(tabWidth+4),y+89,tabWidth-3,36),()=>{_templateSource=index;_templatePage=0;_rebuild=true;},i==_templateSource);
                }
                var source=sources[_templateSource];
                var area=new Rectangle(x,y+137,width,panel.Bottom-85-(y+137));
                if(_templateCards)DrawTemplateCards(source,area,panel);
                else DrawTemplateGrid(source,area);
            }
            private void DrawTemplateGrid(EditorTemplateSource source,Rectangle area)
            {
                int cellWidth=area.Width/10,rows=(source.StageCount+9)/10;
                int cellHeight=Math.Clamp(area.Height/Math.Max(1,rows),34,72);
                for(int i=0;i<source.StageCount;i++)
                {
                    int number=i+1;var bounds=new Rectangle(area.X+i%10*cellWidth,area.Y+i/10*cellHeight,cellWidth-6,cellHeight-6);
                    Button("",bounds,()=>LoadTemplate(source,number),diagnosticName:$"template.{source.Variant}.{number:00}");
                    if(cellHeight>=48)StagePicture(source,number,new(bounds.X+4,bounds.Y+18,bounds.Width-8,bounds.Height-22));
                    Label(number.ToString("00"),cellHeight>=48?new(bounds.X+5,bounds.Y+1,40,17):bounds,cellHeight>=48?12:15,TextColor,centered:cellHeight<48);
                }
                Label($"{source.StageCount} stages  /  Cards and Large show bigger maps with details",new(area.X,area.Bottom+10,area.Width-130,38),16,Muted);
            }
            private static string Count(int value,string noun)=>$"{value} {noun}{(value==1?"":"s")}";
            private void DrawTemplateCards(EditorTemplateSource source,Rectangle area,Rectangle panel)
            {
                int perPage=CardColumns*CardRows,pages=Math.Max(1,(source.StageCount+perPage-1)/perPage);
                _templatePage=Math.Clamp(_templatePage,0,pages-1);
                int cardWidth=area.Width/CardColumns,cardHeight=area.Height/CardRows;
                for(int slot=0;slot<perPage;slot++)
                {
                    int number=_templatePage*perPage+slot+1;
                    if(number>source.StageCount)break;
                    var bounds=new Rectangle(area.X+slot%CardColumns*cardWidth,area.Y+slot/CardColumns*cardHeight,cardWidth-10,cardHeight-10);
                    var stage=StagePreviewFor(source,number).Stage;
                    Button("",bounds,()=>LoadTemplate(source,number),diagnosticName:$"template.{source.Variant}.{number:00}");
                    Box(new(bounds.X+1,bounds.Y+1,bounds.Width-2,30),new Color(29,43,63));
                    Label($"Stage {number:00}",new(bounds.X+10,bounds.Y+2,bounds.Width/2,28),16,Gold);
                    if(stage!=null)Label($"Pyramid {stage.Pyramid}",new(bounds.X+bounds.Width/2,bounds.Y+2,bounds.Width/2-10,28),13,Muted);
                    StagePicture(source,number,new(bounds.X+8,bounds.Y+36,bounds.Width-16,bounds.Height-68));
                    if(stage!=null)Label($"{Count(stage.Rooms.Count,"room")}  ·  {Count(stage.SoulStones.Count,"stone")}  ·  {Count(stage.Coffins.Count,"foe")}",new(bounds.X+10,bounds.Bottom-30,bounds.Width-20,26),13,Muted,centered:true);
                }
                int pagerY=panel.Bottom-62;
                Button("<",new(area.X,pagerY,44,34),()=>{_templatePage--;_rebuild=true;},enabled:_templatePage>0,diagnosticName:"templates.previous");
                Label($"Stages {_templatePage*perPage+1}-{Math.Min(source.StageCount,(_templatePage+1)*perPage)} of {source.StageCount}",new(area.X+50,pagerY,220,34),16,Muted,centered:true);
                Button(">",new(area.X+276,pagerY,44,34),()=>{_templatePage++;_rebuild=true;},enabled:_templatePage<pages-1,diagnosticName:"templates.next");
                Label("Wheel or PageUp / PageDown: change page",new(area.X+336,pagerY,area.Width-450,34),14,Muted);
            }
            private void DrawSlots(Rectangle panel)
            {
                int x=panel.X+24,y=panel.Y+20,width=panel.Width-48;
                Label("Local Slots",new(x,y,width,34),25,Gold);
                Button("Load a slot",new(x,y+50,145,34),()=>{_slotSave=false;_rebuild=true;},!_slotSave);
                Button("Save a copy to slot",new(x+157,y+50,190,34),()=>{_slotSave=true;_rebuild=true;},_slotSave);
                for(int i=0;i<10;i++)
                {
                    int slot=i+1;string path=Path.Combine(RomContent.CustomLevelsDirectory,$"custom_stage_{slot:00}.json");bool exists=File.Exists(path);
                    string title=$"{slot:00}  /  {(exists?"Saved level":"Empty")}";
                    Button(title,new(x+i%2*(width/2),y+112+i/2*47,width/2-10,38),()=>
                    {
                        if(_slotSave)
                        {
                            if(exists){_message=$"Replace the level in local slot {slot:00}?";_pending=()=>SaveSlot(slot);_modal="replace-slot";_rebuild=true;}
                            else SaveSlot(slot);
                        }
                        else Guard(()=>LoadDocument(LevelDocument.Load(path,RomContent.Variant) with{Name=$"Slot {slot:00}"},null,true));
                    },enabled:_slotSave||exists);
                }
                Label("External files: use Open or Save As in the main toolbar.",new(x,panel.Bottom-75,width-100,35),16,Muted);
            }
            private void SaveSlot(int slot)
            {
                _editor.SaveToSlot(slot);
                if(_state.Path==null){_state.SavedJson=_editor.BuildJson();DeleteRecovery();}
                _status=$"Saved a copy to local slot {slot:00}.";_modal=null;_rebuild=true;
            }
        }
    }
}
