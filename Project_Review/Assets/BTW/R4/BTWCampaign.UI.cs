using UnityEngine;
using UnityEngine.InputSystem;

namespace BTW
{
    public sealed partial class BTWCampaign
    {
        static readonly Color Ink = new(.072f,.081f,.079f,.94f), Ivory = new(.94f,.92f,.84f),
            Amber = new(.83f,.66f,.40f), Muted = new(.72f,.75f,.70f);
        string locationCaption, stoneLabel;
        int displayedStones = -1;
        GUIStyle title, heading, body, small, action, value;
        float width, height, left, top, line;
        int buttonIndex, selected, lastCount, pressedControl = -1, drawnFrame = -1;
        Vector2 pointer, previousPointer;
        bool pointerMoved, pointerDown, pointerUp, pointerHeld, submit;
        float menuScale;
        
        void Styles()
        {
            if (title != null) return;
            GUIStyle TextStyle(int size, Color color, FontStyle weight = FontStyle.Normal)
            {
                var style = new GUIStyle(GUI.skin.label) {fontSize = size, fontStyle = weight, alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(), wordWrap = true};
                style.normal.textColor = color;
                return style;
            }
            title = TextStyle(77, Ivory); heading = TextStyle(39, Ivory); body = TextStyle(18, Ivory);
            small = TextStyle(15, Muted); value = TextStyle(15, Amber, FontStyle.Bold);
            action = TextStyle(21, Ivory); action.padding = new RectOffset(19,10,0,0);
        }

        static void Fill(Rect rect, Color color)
        {
            var old = GUI.color; GUI.color = color; GUI.DrawTexture(rect, Texture2D.whiteTexture); GUI.color = old;
        }
        static void Text(float x,float y,float w,float h,string copy,GUIStyle style) =>
            GUI.Label(new Rect(x,y,w,h),copy,style);

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            Styles();
            float scale = Mathf.Min(Screen.width/1024f, Screen.height/680f);
            scale = Mathf.Max(.32f, scale);
            menuScale = scale;
            width = Screen.width/scale; height = Screen.height/scale;
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            if (page == Page.Playing && !loading) DrawHud();
            else DrawPage();
            GUI.matrix = matrix;
        }

        void DrawPage()
        {
            if (level < 0 && BTWCampaignConfig.Current.menuImage)
                GUI.DrawTexture(new Rect(0,0,width,height), BTWCampaignConfig.Current.menuImage, ScaleMode.ScaleAndCrop);
            Fill(new Rect(0,0,width,height),new Color(.03f,.04f,.04f,level < 0 ? .13f : .65f));
            float pane = page == Page.Controls || page == Page.Options ? 640 : 535;
            Fill(new Rect(0,0,pane,height), Ink);
            Fill(new Rect(pane,0,1,height),new Color(.67f,.60f,.44f,.32f));
            left = 55; top = Mathf.Max(30,(height-615)*.5f);
            if (loading) { Text(left,height*.46f,460,100,loadStatus ?? "Travelling…",body); return; }
            buttonIndex = 0;
            bool freshFrame = drawnFrame != Time.frameCount;
            drawnFrame = Time.frameCount;
            var mouse = Mouse.current;
            var keys = Keyboard.current;
            previousPointer = pointer;
            Vector2 pixels = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            pointer = new Vector2(pixels.x / menuScale,(Screen.height-pixels.y) / menuScale);
            pointerMoved = (pointer-previousPointer).sqrMagnitude > .1f;
            pointerDown = freshFrame && mouse != null && mouse.leftButton.wasPressedThisFrame;
            pointerUp = freshFrame && mouse != null && mouse.leftButton.wasReleasedThisFrame;
            pointerHeld = mouse != null && mouse.leftButton.isPressed;
            submit = freshFrame && keys != null && (keys.enterKey.wasPressedThisFrame || keys.spaceKey.wasPressedThisFrame);
            if (focusOnNextDraw) { selected = 0; pressedControl = -1; focusOnNextDraw = false; }
            if (freshFrame && keys != null && lastCount > 0)
            {
                if (keys.downArrowKey.wasPressedThisFrame || keys.tabKey.wasPressedThisFrame) selected = (selected+1)%lastCount;
                if (keys.upArrowKey.wasPressedThisFrame) selected = (selected+lastCount-1)%lastCount;
            }
            switch (page)
            {
                case Page.Title:
                    Fill(new Rect(left,top+57,48,3),Amber);
                    Text(left,top+76,450,178,"Beyond\nthe Walls",title);
                    Text(left,top+265,410,55,"Get through the border. Bring help home.",body);
                    if (!string.IsNullOrEmpty(loadError)) Text(left,top+308,420,32,loadError,small);
                    line = top + 343;
                    if (ReadSave(out var save) && Button("Continue   ·   " + Titles[save.chapter])) Load(Levels[save.chapter]);
                    if (Button("New game")) { Save(0,0); Load(Levels[0]); }
                    if (Button("How to play")) SetPage(Page.Controls);
                    if (Button("Options")) SetPage(Page.Options);
                    if (Button(Application.platform == RuntimePlatform.WebGLPlayer ? "Leave game" : "Quit"))
                    {
                        if (Application.platform == RuntimePlatform.WebGLPlayer || Application.isEditor) SetPage(Page.Leaving);
                        else Application.Quit();
                    }
                    break;
                case Page.Pause:
                    Header(Titles[level], "Paused");
                    if (Button("Resume")) SetPage(Page.Playing);
                    if (Button("Restart chapter")) Load(Levels[level]);
                    if (Button("Options")) SetPage(Page.Options);
                    if (Button("Controls")) SetPage(Page.Controls);
                    if (Button("Main menu")) Load(Menu);
                    break;
                case Page.Controls:
                    Header("Beyond the Walls", "How to play");
                    Row("W A S D   /   Mouse","Move and look around.");
                    Row("Left Shift","Sprint while stamina lasts.");
                    Row(Application.platform == RuntimePlatform.WebGLPlayer ? "C" : "Left Ctrl   /   C",
                        "Hold to crouch. Cover breaks sight.");
                    Row("E","Use the highlighted object or collect a stone.");
                    Row("Right mouse","Hold to aim. The ring marks the landing point.");
                    Row("Left mouse","Throw while aiming. Nearby patrols investigate.");
                    Row("Esc","Pause and release the mouse.");
                    Text(left,line+8,525,90,"Wait for suspicion to fade behind cover. Water restores stamina and food restores health. Follow the objective to reach the next chapter.",body);
                    line += 112;
                    if (Button("Back")) Back();
                    break;
                case Page.Options:
                    Header("Beyond the Walls", "Options");
                    BTWPreferences.Master = Slider("Master volume",BTWPreferences.Master,0,1);
                    BTWPreferences.Music = Slider("Music",BTWPreferences.Music,0,1);
                    BTWPreferences.Ambience = Slider("Ambience",BTWPreferences.Ambience,0,1);
                    BTWPreferences.Effects = Slider("Sound effects",BTWPreferences.Effects,0,1);
                    BTWPreferences.SetLook(Slider("Mouse sensitivity",BTWPreferences.Sensitivity,.25f,3),BTWPreferences.InvertY);
                    AudioListener.volume = BTWPreferences.Master;
                    if (Button("Invert vertical look     " + (BTWPreferences.InvertY ? "On" : "Off"))) BTWPreferences.SetLook(BTWPreferences.Sensitivity,!BTWPreferences.InvertY);
                    if (Button("Difficulty     " + new[]{"Easy","Medium","Hard"}[BTWPreferences.Difficulty])) BTWPreferences.Difficulty = (BTWPreferences.Difficulty+1)%3;
                    if (Button("Picture     " + (BTWPreferences.Quality == 1 ? "Cinematic" : "Balanced"))) BTWPreferences.Quality = 1-BTWPreferences.Quality;
                    if (Button("Save & back")) Back();
                    break;
                case Page.Result:
                    bool won = objectives.Escaped;
                    Header(Titles[level], won ? level == 2 ? "The message arrived" : "Chapter complete" : kit.Health<=0 ? "Exhausted" : "Captured");
                    string detail = !won ? objectives.FailureReason :
                        level == 2 ? "Across the border, she delivered the village’s plea. By morning, her neighbours were organising help." :
                        level == 0 ? "Beyond the northern wall, the forest opens ahead." : "From the shelter, she can see the lights at the border.";
                    Text(left,line,421,96,detail,body); line += 110;
                    if (won)
                    {
                        Row("Objectives",completed.ToString()); Row("Supplies recovered",supplies.ToString());
                        Row("Undetected bonus",objectives.PursuitOccurred ? "0" : "+150");
                        Row("Campaign score",(entryScore+chapterScore).ToString()); line+=15;
                    }
                    if (!won && Button("Retry chapter")) Load(Levels[level]);
                    if (won && level<2 && Button("Continue to " + Titles[level+1])) Load(Levels[level+1]);
                    if (won && level==2 && Button("Play again")) { Save(0,0); Load(Levels[0]); }
                    if (Button("Main menu")) Load(Menu);
                    break;
                case Page.Leaving:
                    Header("Beyond the Walls","Leaving the game");
                    Text(left,line,400,74,"You can close this tab or return to the title screen.",body); line += 100;
                    if (Button("Return to title")) SetPage(Page.Title);
                    break;
            }
            lastCount = buttonIndex;
            if (pointerUp) pressedControl = -1;
        }

        void Header(string caption,string text)
        {
            Text(left,top+42,465,30,caption,value);
            Text(left,top+80,510,63,text,heading);
            Fill(new Rect(left,top+157,46,2),Amber); line = top+189;
        }
        void Row(string label,string description)
        {
            Text(left,line,176,36,label,value); Text(left+183,line,365,36,description,body); line+=39;
        }
        float Slider(string label,float current,float min,float max)
        {
            Text(left,line,192,36,label,body);
            int index = buttonIndex++;
            Rect area = new Rect(left+195,line,250,39);
            bool over = area.Contains(pointer);
            if (over && (pointerMoved || pointerDown)) selected=index;
            if (over && pointerDown) pressedControl=index;
            float result=current;
            if (pressedControl==index && (pointerHeld || pointerUp))
                result=Mathf.Lerp(min,max,Mathf.Clamp01((pointer.x-left-201)/235f));
            if (selected==index && Keyboard.current != null)
            {
                float step=(max-min)/20;
                if (Keyboard.current.leftArrowKey.wasPressedThisFrame) result=Mathf.Max(min,current-step);
                if (Keyboard.current.rightArrowKey.wasPressedThisFrame) result=Mathf.Min(max,current+step);
            }
            Meter(left+201,line+17,235,Mathf.InverseLerp(min,max,result), selected==index ? Amber : Muted);
            Fill(new Rect(left+199+235*Mathf.InverseLerp(min,max,result),line+11,5,15),Ivory);
            Text(left+450,line,75,36,max>1 ? current.ToString("0.00")+"×" : Mathf.RoundToInt(current*100)+"%",small);
            line+=43; return result;
        }
        bool Button(string label)
        {
            int index = buttonIndex++;
            var rect = new Rect(left,line,420,40); line+=46;
            bool over = rect.Contains(pointer);
            if (over && (pointerMoved || pointerDown)) selected = index;
            if (over && pointerDown) pressedControl=index;
            bool active = selected == index;
            Fill(rect,active ? new Color(.25f,.27f,.24f,.92f) : new Color(.16f,.18f,.17f,.68f));
            if (active) Fill(new Rect(rect.x,rect.y,3,rect.height),Amber);
            GUI.Label(rect,label,action);
            bool pressed = (over && pointerUp && pressedControl==index) || (active && submit);
            if (pressed) { submit=false; pointerUp=false; pressedControl=-1; }
            if (pressed && menuClick && BTWCampaignConfig.Current.pickup)
                menuClick.PlayOneShot(BTWCampaignConfig.Current.pickup,.26f*BTWPreferences.Effects);
            return pressed;
        }

        void DrawHud()
        {
            float x=28, y=27;
            Fill(new Rect(x,y,405,76),new Color(.045f,.055f,.05f,.80f));
            Fill(new Rect(x,y,3,76),Amber);
            locationCaption ??= Titles[level].ToUpperInvariant();
            Text(x+16,y+8,380,24,locationCaption,value);
            Text(x+16,y+32,380,35,objectives.CurrentObjective,body);
            float bottom = height-84;
            Fill(new Rect(x,bottom,292,57),Ink);
            Text(x+13,bottom+3,106,25,"Health",small); Text(x+112,bottom+3,105,25,"Stamina",small);
            Meter(x+14,bottom+35,80,kit.Health,Ivory); Meter(x+112,bottom+35,80,player.Stamina,Muted);
            if (displayedStones != kit.Stones) { displayedStones = kit.Stones; stoneLabel = "Stones  "+displayedStones; }
            Text(x+205,bottom+4,84,46,stoneLabel,value);
            float cx=width*.5f, cy=height*.5f;
            if (objectives.CurrentRisk>.04f)
            {
                Fill(new Rect(cx-100,33,200,40),Ink);
                Text(cx-87,35,183,27,objectives.CurrentRisk>=.68f ? "Patrol on alert" : "Suspicion rising",body);
                Meter(cx-87,65,174,objectives.CurrentRisk,Amber);
            }
            if (player.IsAiming)
            {
                Fill(new Rect(cx-8,cy,5,1),Ivory); Fill(new Rect(cx+3,cy,5,1),Ivory);
                if (kit.ClearRelease && kit.HasLanding)
                {
                    Vector3 vp=player.playerCamera.WorldToViewportPoint(kit.Landing);
                    if(vp.z>0) Text(vp.x*width-7,(1-vp.y)*height-13,22,25,"○",value);
                }
            }
            else if (interactor.Current)
            {
                var item=interactor.Current;
                bool full=item.kind==BTWInteractable.InteractionKind.Stone && kit.Stones>=kit.capacity;
                string prompt=full?"Stone pouch full":"E    "+item.PromptText;
                float w=body.CalcSize(new GUIContent(prompt)).x+34;
                Fill(new Rect(cx-w/2,cy+54,w,37),Ink); Text(cx-w/2+17,cy+54,w-20,37,prompt,body);
            }
            else if (Cursor.lockState == CursorLockMode.Locked) Fill(new Rect(cx-1,cy-1,2,2),Muted);
            if (!string.IsNullOrEmpty(objectives.Notification))
            {
                var msg=objectives.Notification; float w=small.CalcSize(new GUIContent(msg)).x+28;
                Fill(new Rect(cx-w/2,height-132,w,30),Ink); Text(cx-w/2+14,height-132,w-20,30,msg,small);
            }
            if (Cursor.lockState != CursorLockMode.Locked) Text(cx-104,height-66,220,32,"Click to capture the mouse",body);
        }
        static void Meter(float x,float y,float w,float amount,Color color)
        { Fill(new Rect(x,y,w,3),new Color(.27f,.29f,.26f)); Fill(new Rect(x,y,w*Mathf.Clamp01(amount),3),color); }
    }
}
