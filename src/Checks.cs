using System.Drawing.Imaging;
using System.Text.Json;

namespace KleinPet;

internal sealed partial class PetForm
{
    internal void CheckUpgrade(string output)
    {
        if(persistSettings)throw new InvalidOperationException();
        Directory.CreateDirectory(output);
        static void Require(bool test,string message)
        { if(!test)throw new InvalidDataException(message); }
        var log=new List<string>();
        int coins=settings.GoldCoins;
        var ai=LocalChatForm.LoadSettings();
        using(var chat=new LocalChatForm(()=>{},_=>{},_=>{}))
        {
            var prompt=chat.Messages("你会想家吗？","离线测试用的占位文字");
            Require(prompt.Count==3 && prompt[0]["content"]==ai.SystemPrompt &&
                prompt[1]["content"].Contains(KleinVoice.BookNote)&&!prompt[1]["content"].Contains("主人"),"人设或参考提示词错误");
            Require(prompt[^1]["content"]=="你会想家吗？","聊天消息不符");
        }
        var path=Program.ExistingData("ai-settings.json");
        if(File.Exists(path))
        {
            var before=JsonSerializer.Deserialize<AiSettings>(File.ReadAllText(path))!;
            Require(before.LocalModel==ai.LocalModel && before.ApiModel==ai.ApiModel && before.Mode==ai.Mode &&
                before.ApiEndpoint==ai.ApiEndpoint && before.LocalEndpoint==ai.LocalEndpoint &&
                string.IsNullOrEmpty(before.ApiKey)==string.IsNullOrEmpty(ai.ApiKey),"模型或接口设置不匹配");
        }
        bool standard=ai.SystemPrompt==KleinVoice.Prompt;
        Require(standard||path.StartsWith(Program.DataDir,StringComparison.OrdinalIgnoreCase),"继承了旧人设");
        log.Add("人设="+(standard?"克莱恩":"自定义")+"，模式与模型保持一致，金镑="+coins);
        var all=new HashSet<string>();
        for(int i=0;i<KleinVoice.Stories.Length;i++)
        {
            string? prev=null;
            var row=KleinVoice.Stories[i];
            Require(clips.ContainsKey(row.Clip),row.Topic+" 缺少互动");
            for(int round=0;round<3;round++)
            {
                var seen=new HashSet<string>();
                foreach(var _ in row.Lines)
                {
                    string line=KleinVoice.Story(i);
                    Require(prev!=line && seen.Add(line) && !line.Contains("本喵") && !line.Contains("主人"),"话题重复或称呼错误");
                    all.Add(line);prev=line;
                }
            }
        }
        Require(all.Count==28,"缺少日常话题");
        log.Add($"日常话题 {KleinVoice.Stories.Length} 组，{all.Count} 句，逐组验证三轮。");
        settings.Sleep=false;autoNapping=false;
        ApplySize(1f);previewControls=true;bubbleUntil=0;
        int opened=0; QueueClick(()=>opened++);Require(single.Enabled && opened==0,"未等待双击");
        secondPress=true;QueueClick(()=>opened++);
        Require(!single.Enabled && opened==1 && actionUntil<=0 && settings.GoldCoins==coins,"双击聊天");
        double now=clock.Elapsed.TotalSeconds;
        TypingPulse(now);Require(typingUntil>now,"键盘跟打");
        using(var frame=RenderScene(now+.15))
            Require(FindSubject(frame,new Rectangle(35,115,240,210)).Width>60,"猫咪跟打");
        Require(deskSprites?.Height==563 && settings.GoldCoins==coins,"键盘素材或余额异常");
        var wav=KeySound(18);
        Require(wav.Length==44+2117*2 && wav[0]=='R' && wav[8]=='W' && wav.Skip(44).Any(x=>x!=0),"键音数据异常");
        Require(KeySound(0).Skip(44).All(x=>x==0),"静音错误");
        log.Add("双击聊天、猫咪跟打、键音数据与静音验证通过。");
        HandleChatIntent("我有点难过"); BeginAiChat();
        Require(action=="comfort-pat","思考时打断安慰");
        EndAiChat(true);Require(action=="comfort-pat","回复打断安慰");
        HandleChatIntent("我不想抱抱");Require(action!="comfort-hug","应尊重拒绝");
        aiState=null;actionUntil=0;typingUntil=0;lastInteraction=0;
        var scratch=Path.Combine(output,"tools");
        Directory.CreateDirectory(scratch);
        var todo=Path.Combine(scratch,"todo-test.json");
        var book=new Notebook(todo);
        Require(book.Edit(list=>{list.Clear();list.Add(new TaskNote("试写",DateTime.Now.AddMinutes(-2)));}),"写入待办");
        book.MarkNotified(book.Items[0]);
        Require(book.Edit(list=>list[0]=list[0] with {Done=true}),"保存完成状态");
        var test=new Notebook(todo);
        Require(test.Items[0] is {Done:true,Notified:true},"读取待办");
        var found=FileLookup.Find(scratch,"TODO-test",CancellationToken.None);
        Require(found.Results.Count==1 && found.Results[0].Equals(todo,StringComparison.OrdinalIgnoreCase),"文件名匹配");
        using(var window=new DeskTools(test))window.RefreshTasks();
        log.Add("情绪动作、拒绝互动、待办读写、按文件名查找验证通过。");
        using(var sheet=new Bitmap(960,664))
        {
            using var g=Graphics.FromImage(sheet);
            g.Clear(Color.FromArgb(234,226,211));
            void Tile(int i,double t)
            {
                using var scene=RenderScene(t);
                g.DrawImageUnscaled(scene,i%3*320,i/3*332);
            }
            actionStarted=0;actionUntil=0;bubbleUntil=50;landedAt=-10;
            bubble=KleinVoice.Stories[0].Lines[1]; Tile(0,1);
            action="shy";actionUntil=6;bubble=KleinVoice.Stories[5].Lines[2];Tile(1,1);
            action="loaf";bubble=KleinVoice.Stories[4].Lines[2];Tile(2,1);
            actionUntil=0;typingUntil=8;bubble="还有一行？写完就去吃饭吧。";Tile(3,1);
            typingUntil=0;action="comfort-hug";actionUntil=9;bubble="礼帽得先摘下来。\n好了，这样抱着就不会硌着你了。";Tile(4,1);
            action="greet";bubble=KleinVoice.Stories[1].Lines[1];Tile(5,1);
            sheet.Save(Path.Combine(output,"preview.png"),ImageFormat.Png);
        }
        actionUntil=0;action="idle";reactions.Clear();pinchTimes.Clear();previewControls=false;
        ValidateAnimations();
        log.Add($"原互动自检通过，{clips.Count} 组素材。");
        File.WriteAllText(Path.Combine(output,"persona.txt"),KleinVoice.Prompt);
        File.WriteAllLines(Path.Combine(output,"checks.txt"),log);
    }
}
