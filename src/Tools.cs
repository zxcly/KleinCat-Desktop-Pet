using System.Diagnostics;
using System.Text.Json;

namespace KleinPet;

internal sealed record TaskNote(string Title, DateTime? Due, bool Done=false, bool Notified=false)
{
    public override string ToString() => Title+(Due.HasValue?$"    ·    {Due:MM/dd HH:mm}":"");
}

internal sealed class Notebook
{
    private readonly string file;
    internal List<TaskNote> Items {get;private set;}=new();
    internal string? Error {get;private set;}
    internal Notebook(string? path=null)
    {
        file=path??Path.Combine(Program.DataDir,"todos.json");
        if(!File.Exists(file))return;
        try
        {
            var saved=JsonSerializer.Deserialize<List<TaskNote>>(File.ReadAllText(file))??throw new JsonException();
            if(saved.Any(t=>t==null || string.IsNullOrWhiteSpace(t.Title)))throw new JsonException();
            Items=saved;
        }
        catch(Exception e) when(e is JsonException or IOException or UnauthorizedAccessException)
        { Error="原有待办暂时无法读取，为保留原件已暂停写入。"; }
    }
    internal bool Edit(Action<List<TaskNote>> change)
    {
        if(Error!=null)return false;
        var list=Items.ToList();change(list);
        try{Store.Write(file,list);Items=list;return true;}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException)
        {Error="保存失败，请检查本地存储。";return false;}
    }
    internal void MarkNotified(TaskNote note)
    {
        int id=Items.IndexOf(note);
        if(id<0)return;
        if(!Edit(list=>list[id]=note with {Notified=true}))Items[id]=note with {Notified=true};
    }
}

internal static class FileLookup
{
    internal static bool Local(string path)
    {
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\",StringComparison.Ordinal))return false;
        try
        {
            if(new DriveInfo(Path.GetPathRoot(path)!).DriveType is not (DriveType.Fixed or DriveType.Removable))return false;
            for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)
                if((dir.Attributes&FileAttributes.ReparsePoint)!=0)return false;
            return true;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException){return false;}
    }
    internal static (List<string> Results,bool Partial) Find(string root,string term,CancellationToken token)
    {
        var options=new EnumerationOptions { IgnoreInaccessible=true,RecurseSubdirectories=false,
            AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System };
        var queue=new Queue<string>();queue.Enqueue(root);
        var results=new List<string>();
        term=term.Trim();
        if(term.Length==0 || !Local(root))return(results,false);
        int visited=0;bool incomplete=false;
        while(queue.TryDequeue(out var folder))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                foreach(var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*",options))
                {
                    token.ThrowIfCancellationRequested();
                    if(++visited>100000)return(results,true);
                    if(entry is DirectoryInfo dir){queue.Enqueue(dir.FullName);continue;}
                    if(!entry.Name.Contains(term,StringComparison.OrdinalIgnoreCase))continue;
                    results.Add(entry.FullName);
                    if(results.Count>=150)return(results,true);
                }
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { incomplete=true; }
        }
        return(results,incomplete);
    }
}

internal sealed class DeskTools : Form
{
    private readonly Notebook tasks;
    private readonly TabControl tabs=new(){Dock=DockStyle.Fill,Padding=new Point(24,8)};
    private readonly TextBox keyword=new(){Dock=DockStyle.Fill,PlaceholderText="输入文件名关键词，按 Enter 查找"};
    private readonly ComboBox root=new(){Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList};
    private readonly ListView hits=new(){Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,HideSelection=false,MultiSelect=false,ShowItemToolTips=true};
    private readonly Label hint=Caption("只匹配文件名。双击结果，在资源管理器中定位。");
    private readonly TextBox note=new(){Dock=DockStyle.Fill,MaxLength=120,PlaceholderText="记下想做的事，按 Enter 添加"};
    private readonly CheckBox alarm=new(){Text="到时提醒",Dock=DockStyle.Fill,AutoSize=true};
    private readonly DateTimePicker due=new(){CustomFormat="yyyy-MM-dd  HH:mm",Format=DateTimePickerFormat.Custom,ShowUpDown=true,Enabled=false,Dock=DockStyle.Fill};
    private readonly CheckedListBox entries=new(){Dock=DockStyle.Fill,IntegralHeight=false,CheckOnClick=true,HorizontalScrollbar=true};
    private readonly Label status=Caption("");
    private CancellationTokenSource? active;
    private bool updating;
    private sealed record Folder(string Label,string FullPath)
    { public override string ToString()=>Label; }
    private static Label Caption(string title)=>new(){Text=title,TextAlign=ContentAlignment.MiddleLeft,Dock=DockStyle.Fill,AutoEllipsis=true,ForeColor=Color.FromArgb(107,82,68)};
    private static Button ActionButton(string text,EventHandler click)
    {
        var b=new Button {Text=text,Dock=DockStyle.Fill,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(78,57,49),
            ForeColor=Color.White,AutoSize=true,Margin=new Padding(5,1,2,4)};
        b.FlatAppearance.BorderSize=0;b.Click+=click;
        return b;
    }
    internal DeskTools(Notebook tasks)
    {
        this.tasks=tasks;
        Text="克莱恩的随身笔记";Font=new Font("Microsoft YaHei UI",10.25f);
        BackColor=Color.FromArgb(251,246,234);ForeColor=Color.FromArgb(64,48,41);
        StartPosition=FormStartPosition.CenterScreen;
        MinimumSize=new Size(650,415);ClientSize=new Size(760,485);Padding=new Padding(15);
        var header=new Label{Text="黑荆棘    /    随身笔记",Height=52,Dock=DockStyle.Top,Font=new Font("Microsoft YaHei UI",16,FontStyle.Bold)};
        Controls.Add(tabs);Controls.Add(header);
        var find=AddPage("快搜文件");
        foreach(var folder in new[]{new Folder("桌面",Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            new Folder("文档",Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            new Folder("下载",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"))})
            if(FileLookup.Local(folder.FullPath))root.Items.Add(folder);
        if(root.Items.Count>0)root.SelectedIndex=0;
        root.SelectedIndexChanged+=(_,_)=>{CancelSearch();hits.Items.Clear();hint.Text=(root.SelectedItem as Folder)?.FullPath??"";};
        find.Controls.Add(root,0,0);find.Controls.Add(keyword,1,0);
        find.Controls.Add(ActionButton("查找",async(_,_)=>await SearchAsync()),2,0);
        find.Controls.Add(ActionButton("选目录",(_,_)=>{
            using var picker=new FolderBrowserDialog{Description="选择本地文件夹",ShowNewFolderButton=false};
            if(picker.ShowDialog(this)!=DialogResult.OK)return;
            if(!FileLookup.Local(picker.SelectedPath)){hint.Text="请选本地磁盘上的普通目录。";return;}
            root.SelectedIndex=root.Items.Add(new Folder(new DirectoryInfo(picker.SelectedPath).Name,picker.SelectedPath));
        }),0,1);
        find.Controls.Add(hint,1,1);find.SetColumnSpan(hint,2);
        hits.Columns.Add("文件名",235);hits.Columns.Add("所在文件夹",415);
        hits.Resize+=(_,_)=>hits.Columns[1].Width=Math.Max(170,hits.ClientSize.Width-245);
        hits.ItemActivate+=(_,_)=>Reveal();
        find.Controls.Add(hits,0,2);find.SetColumnSpan(hits,3);
        find.Controls.Add(ActionButton("停止查找",(_,_)=>{CancelSearch();hint.Text="已停止查找。";}),0,3);
        find.Controls.Add(ActionButton("定位文件",(_,_)=>Reveal()),2,3);
        keyword.KeyDown+=async(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;await SearchAsync();}};

        var todo=AddPage("待办清单");
        todo.Controls.Add(note,0,0);todo.SetColumnSpan(note,2);
        todo.Controls.Add(ActionButton("添加",(_,_)=>AddNote()),2,0);
        todo.Controls.Add(alarm,0,1);due.Value=DateTime.Now.AddMinutes(30);
        alarm.CheckedChanged+=(_,_)=>due.Enabled=alarm.Checked;
        todo.Controls.Add(due,1,1);todo.Controls.Add(entries,0,2);todo.SetColumnSpan(entries,3);
        todo.Controls.Add(status,0,3);todo.SetColumnSpan(status,2);
        todo.Controls.Add(ActionButton("移除所选",(_,_)=>{
            int index=entries.SelectedIndex;
            if(index<0)return;
            if(MessageBox.Show(this,"移除选中的这项待办吗？","克喵",MessageBoxButtons.OKCancel)==DialogResult.OK)
            {tasks.Edit(list=>list.RemoveAt(index));RefreshTasks();}
        }),2,3);
        note.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;AddNote();}};
        entries.ItemCheck+=(_,e)=>{
            if(updating)return;
            if(!tasks.Edit(list=>list[e.Index]=list[e.Index] with {Done=e.NewValue==CheckState.Checked}))e.NewValue=e.CurrentValue;
            UpdateCount();
        };
        tabs.SelectedIndexChanged+=(_,_)=>{if(tabs.SelectedIndex==1)RefreshTasks();};
        FormClosing+=(_,_)=>CancelSearch();
        RefreshTasks();
    }
    private TableLayoutPanel AddPage(string title)
    {
        var page=new TabPage(title){BackColor=BackColor,Padding=new Padding(12)};
        var table=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=4,ColumnCount=3};
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,125));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,108));
        foreach(int n in new[]{42,42,0,44})table.RowStyles.Add(n==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,n));
        page.Controls.Add(table);tabs.TabPages.Add(page);return table;
    }
    internal void OpenTab(bool showTasks)
    {
        tabs.SelectedIndex=showTasks?1:0;
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        Show();Activate();
        if(showTasks)note.Focus();else {keyword.Focus();keyword.SelectAll();}
    }
    private void AddNote()
    {
        string title=note.Text.Trim();
        if(title.Length==0)return;
        DateTime? when=alarm.Checked?new DateTime(due.Value.Year,due.Value.Month,due.Value.Day,due.Value.Hour,due.Value.Minute,0):null;
        if(when<=DateTime.Now){status.Text="请选一个未来的提醒时间。";return;}
        if(tasks.Edit(list=>list.Insert(0,new TaskNote(title,when)))){note.Clear();alarm.Checked=false;note.Focus();}
        RefreshTasks();
    }
    internal void RefreshTasks()
    {
        if(IsDisposed)return;
        updating=true; entries.BeginUpdate();
        try{entries.Items.Clear();foreach(var t in tasks.Items)entries.Items.Add(t,t.Done);}
        finally{entries.EndUpdate();updating=false;}
        UpdateCount();
    }
    private void UpdateCount()=>status.Text=tasks.Error??$"还有 {tasks.Items.Count(t=>!t.Done)} 件事  ·  勾选完成，克喵运行时提醒。";
    private void CancelSearch(){active?.Cancel();active=null;}
    private async Task SearchAsync()
    {
        string term=keyword.Text.Trim();
        CancelSearch();hits.Items.Clear();
        if(term.Length==0){hint.Text="先输入想找的文件名。";return;}
        if(root.SelectedItem is not Folder folder || !FileLookup.Local(folder.FullPath)){hint.Text="请选择本地文件夹。";return;}
        using var run=new CancellationTokenSource();
        active=run;hint.Text="正在查找…";
        try
        {
            var matches=await Task.Run(()=>FileLookup.Find(folder.FullPath,term,run.Token),run.Token);
            if(IsDisposed || run!=active)return;
            hits.BeginUpdate();
            try{
                foreach(var path in matches.Results)
                    hits.Items.Add(new ListViewItem(new[]{Path.GetFileName(path),Path.GetDirectoryName(path)??""}){Tag=path,ToolTipText=path});
            }
            finally{hits.EndUpdate();}
            hint.Text=$"找到 {hits.Items.Count} 个文件。"+(matches.Partial?"只展示部分结果，试试更具体的目录。":"双击定位。");
        }
        catch(OperationCanceledException){}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException)
        {if(!IsDisposed && active==run)hint.Text="无法访问这个目录。";}
        finally{if(active==run)active=null;}
    }
    private void Reveal()
    {
        if(hits.SelectedItems.Count==0 || hits.SelectedItems[0].Tag is not string path)return;
        if(!File.Exists(path)){hint.Text="这个文件可能已移动，请重新查找。";return;}
        try {Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/select,\""+path+"\""){UseShellExecute=false});}
        catch(Exception ex){hint.Text="无法打开资源管理器。"+ex.Message;}
    }
}