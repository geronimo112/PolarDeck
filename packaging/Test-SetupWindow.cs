using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PolarDeckSetup;

// Test-only entry point. No Show, input simulation or desktop access. Exercise
// the same XAML, layout, request parser and real installer handshake under /S.
static class SetupWindowTests
{
    static void Check(bool ok,string name)
    {
        if(!ok)throw new InvalidDataException(name);
    }
    static void Layout(SetupWindow w)
    {
        var root=(FrameworkElement)w.Content;
        var size=new Size(840,528);
        root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
        Check(w.Part<TextBlock>("Heading").ActualWidth>0,"heading");
        if(w.Current!=SetupWindow.Page.Working)
            Check(w.Part<Button>("Primary").ActualWidth>=180,"primary action");
        if(w.Current==SetupWindow.Page.Options)
        {
            var folder=w.Part<TextBox>("Folder");
            Check(folder.ActualWidth>=280&&w.Part<Button>("Browse").ActualWidth>65,"path controls");
            Check(folder.TextWrapping==TextWrapping.Wrap&&folder.MaxLines>=2,"long path wrapping");
            var bottom=w.Part<CheckBox>("Shortcut").TranslatePoint(new Point(0,w.Part<CheckBox>("Shortcut").ActualHeight),root);
            var action=w.Part<Button>("Primary").TranslatePoint(new Point(0,0),root);
            Check(bottom.Y+5<action.Y,"form and button separation");
        }
    }
    static void AwaitReply(SetupWindow w)
    {
        var elapsed=Stopwatch.StartNew();
        while(w.Current==SetupWindow.Page.Working&&elapsed.Elapsed.TotalSeconds<30)
        {
            Thread.Sleep(50);w.Tick(null,EventArgs.Empty);
        }
        Layout(w);
    }
    [STAThread]
    static int Main()
    {
        string report=null;
        try
        {
            string root=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            var info=SetupInfo.Read(root);
            var home=Directory.GetParent(info.DefaultFolder).Parent.FullName;
            Guid id;
            Check(String.Equals(Path.GetDirectoryName(home),Path.GetTempPath().TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)&&
                Path.GetFileName(home).StartsWith("PolarDeck-QA-",StringComparison.Ordinal)&&
                Guid.TryParseExact(Path.GetFileName(home).Substring("PolarDeck-QA-".Length),"N",out id),"isolated root");
            report=Path.Combine(home,"window-result.txt");
            string action=File.ReadAllText(Path.Combine(home,"scenario.txt"));
            RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
            var app=new Application();
            using(var parent=Process.GetProcessById(info.Owner))
            {
                var w=new SetupWindow(info,root,parent,info.Upgrade||info.Remove);
                Layout(w);
                var folder=w.Part<TextBox>("Folder");
                var desktop=w.Part<CheckBox>("Shortcut");
                var login=w.Part<CheckBox>("Startup");
                var install=Path.Combine(home,@"水冷 测试\应用");
                var move=Path.Combine(home,@"更新 目录\PolarDeck");
                if(action=="cancel"||action=="install")
                {
                    Check(!info.Remove&&!info.Upgrade&&info.Folder==info.DefaultFolder,"initial folder");
                    Check(desktop.IsChecked==false&&login.IsChecked==false,"explicit opt-in");
                    folder.Text=home+@"\应用和设置\本地程序\很长的中文名字\安装目录\PolarDeck";
                    Layout(w);
                    Check(folder.LineCount>=2&&folder.HorizontalOffset==0,"long Unicode path");
                    w.Part<Button>("DefaultButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(folder.Text==info.DefaultFolder,"restore default");
                    foreach(string bad in new[]{"relative","C:\\","C:\\a\\..\\b",home+"\\bad*",home+"\\"+new String('x',180)})
                    {
                        folder.Text=bad;w.Proceed();Layout(w);
                        Check(w.Current==SetupWindow.Page.Options&&w.Part<TextBlock>("Error").Text.Length!=0&&
                            !File.Exists(Path.Combine(root,"request.txt")),"local validation");
                    }
                    if(action=="cancel")
                    {
                        w.Close();File.WriteAllText(report,action);return 0;
                    }
                    // The test host accepts only subfolders of the QA root.
                    // Verify that backend rejection returns to the editable page.
                    folder.Text=home;w.Proceed();AwaitReply(w);
                    Check(w.Current==SetupWindow.Page.Options&&w.Part<TextBlock>("Error").Text.Length!=0,"retry");
                    folder.Text=install;desktop.IsChecked=true;login.IsChecked=true;
                }
                else if(action=="move")
                {
                    Check(info.Upgrade&&info.Previous==install&&info.Folder==install,"restored folder");
                    Check(desktop.IsChecked==true&&login.IsChecked==true,"restored options");
                    folder.Text=move;w.Proceed();Layout(w);
                    Check(w.Current==SetupWindow.Page.Move&&w.Part<TextBlock>("NewPath").Text==move&&
                        !Directory.Exists(move)&&!File.Exists(Path.Combine(root,"request.txt")),"confirmation");
                    w.Part<Button>("Secondary").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(w.Current==SetupWindow.Page.Options&&folder.Text==move,"back");
                    w.Proceed();
                }
                else if(action=="update")
                {
                    Check(info.Upgrade&&info.Folder==move&&desktop.IsChecked==true&&login.IsChecked==true,"upgrade");
                    desktop.IsChecked=false;login.IsChecked=false;
                }
                else Check(action=="remove"&&info.Remove&&info.Folder==move&&w.Current==SetupWindow.Page.Remove,"remove");
                w.Part<Button>("Primary").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(w.Current==SetupWindow.Page.Working,"submitted");
                AwaitReply(w);
                Check(w.Current==SetupWindow.Page.Success,"result "+w.Part<TextBlock>("Detail").Text);
                if(action=="install")w.Proceed();else w.Close();
                Check(w.Launch==(action=="install"),"launch only on request");
                File.WriteAllText(report,action);
                return w.Launch?10:0;
            }
        }
        catch(Exception e)
        {
            if(report!=null)File.WriteAllText(report,e.ToString());
            return 2;
        }
    }
}
