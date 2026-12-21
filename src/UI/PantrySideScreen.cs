using System;
using System.Collections.Generic;
using System.Linq;
using Baiye.CryogenicPantry.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Baiye.CryogenicPantry
{
    // Canonical native palette. DESIGN.md mirrors these accepted runtime tokens.
    public static class PantryPalette
    {
        public static readonly Color Ink=Hex("172E45"),Surface=Hex("F2F7FB"),Panel=Hex("E3EDF5"),Accent=Hex("75E7ED"),Muted=Hex("3D586C"),Warning=Hex("AB530C");
        static Color Hex(string h)=>new Color(Convert.ToByte(h.Substring(0,2),16)/255f,Convert.ToByte(h.Substring(2,2),16)/255f,Convert.ToByte(h.Substring(4,2),16)/255f,1);
    }
    internal sealed class StockInputOwner : KInputField
    {
        protected override void OnCmpDisable()
        {
            if(field!=null)field.DeactivateInputField();
            isEditing=false;
            base.OnCmpDisable();
        }
    }

    // Geometry avoids glyphs missing in the game's CJK font.
    internal sealed class PantryGlyph : MaskableGraphic
    {
        internal enum Shape { Minus, Plus, Check, Repeat }
        internal Shape shape;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Vector2 center=rectTransform.rect.center;
            void Triangle(Vector2 a,Vector2 b,Vector2 c)
            {
                int n=mesh.currentVertCount;
                foreach(var p in new[]{a,b,c})mesh.AddVert(center+p,color,Vector2.zero);
                mesh.AddTriangle(n,n+1,n+2);
            }
            void Stroke(Vector2 a,Vector2 b)
            {
                var d=(b-a).normalized;var v=new Vector2(-d.y,d.x);
                Triangle(a+v,b+v,b-v);Triangle(a+v,b-v,a-v);
            }
            if(shape==Shape.Check)
            {
                Stroke(new Vector2(-6,0),new Vector2(-2,-4));
                Stroke(new Vector2(-2,-4),new Vector2(6,5));
            }
            else if(shape==Shape.Repeat)
            {
                for(int sign=-1;sign<=1;sign+=2)
                {
                    Vector2 Arc(float t)=>sign*7*new Vector2(Mathf.Cos(t),Mathf.Sin(t));
                    for(int n=0;n<12;n++)Stroke(Arc(.25f+n*.2f),Arc(.45f+n*.2f));
                    Triangle(sign*new Vector2(-8,0),sign*new Vector2(-8,7),sign*new Vector2(-2,3));
                }
            }
            else
            {
                int d=shape==Shape.Minus?-1:1;
                Triangle(new Vector2(-5*d,7),new Vector2(6*d,0),new Vector2(-5*d,-7));
            }
        }
    }
    public sealed class PantrySideScreen : SideScreenContent
    {
        public LayoutElement ButtonTemplate;
        public LayoutElement HorizontalButtonTemplate;
        public LocText LabelTemplate;
        PantryBuilding target;
        bool built,resetScroll,gasChooserOpen;
        int page;
        float nextRefresh;
        readonly Dictionary<KButton,LocText> captions=new Dictionary<KButton,LocText>();
        readonly Dictionary<KButton,GameObject> buttonRoots=new Dictionary<KButton,GameObject>();
        readonly List<ScriptableObject> styles=new List<ScriptableObject>();
        readonly GameObject[] pages=new GameObject[3];
        readonly KButton[] tabs=new KButton[3];
        readonly Vector3[] corners=new Vector3[4];
        readonly Dictionary<string,Button> minus=new Dictionary<string,Button>(),plus=new Dictionary<string,Button>();
        readonly Dictionary<string,LocText> recipeStatuses=new Dictionary<string,LocText>();
        readonly Dictionary<string,LocText> reserves=new Dictionary<string,LocText>();
        readonly Dictionary<SimHashes,KButton> gasChoices=new Dictionary<SimHashes,KButton>();
        LocText status,temperature,foodTemperature,gas,gasBar,gasSupply,capacity,drinks,water,activity,accounts,productionSummary;
        KButton gasToggle,drinkToggle,gasChoice,cancelGas;
        GameObject gasChooser;
        RectTransform gasFill,foodFill,drinkFill,waterFill;
        LayoutElement size,scrollSize;
        RectTransform contentRect;
        ScrollRect scroll;
        public override bool IsValidForTarget(GameObject go)=>go!=null&&go.GetComponent<PantryBuilding>()?.Ready==true;
        public override int GetSideScreenSortOrder()=>80;
        public override string GetTitle()=>PantryText.T("气调与饮料","Atmosphere & Beverages");
        void ReleaseInputs(){foreach(var input in targetNumbers.Values)if(input.isFocused)input.DeactivateInputField();}
        public override void SetTarget(GameObject go){ReleaseInputs();target=go?.GetComponent<PantryBuilding>();gasChooserOpen=false;page=0;resetScroll=true;if(target==null||!target.Ready){target=null;return;}Build();Refresh();}
        public override void ClearTarget(){ReleaseInputs();target=null;}
        protected override void OnCleanUp(){target=null;foreach(var s in styles)if(s!=null)Destroy(s);styles.Clear();base.OnCleanUp();}
        void Update(){if(target!=null&&target.Ready&&isActiveAndEnabled&&Time.unscaledTime>=nextRefresh){nextRefresh=Time.unscaledTime+.5f;Refresh();}}
        void LateUpdate()
        {
            if(!built||target==null||!target.Ready||!isActiveAndEnabled)return;
            ResizePanel();
            if(resetScroll){scroll.StopMovement();contentRect.anchoredPosition=Vector2.zero;scroll.verticalNormalizedPosition=1;resetScroll=false;}
        }
        static void Layout(VerticalLayoutGroup l,float gap){l.spacing=gap;l.childControlWidth=true;l.childControlHeight=true;l.childForceExpandWidth=true;l.childForceExpandHeight=false;}
        GameObject Group(GameObject parent,string name,Color? background=null)
        {
            var g=new GameObject(name,typeof(RectTransform),typeof(VerticalLayoutGroup));g.layer=gameObject.layer;g.transform.SetParent(parent.transform,false);var l=g.GetComponent<VerticalLayoutGroup>();Layout(l,5);
            if(background.HasValue){g.AddComponent<Image>().color=background.Value;l.padding=new RectOffset(10,10,8,8);}return g;
        }
        GameObject Row(GameObject parent)
        {
            var g=new GameObject("Controls",typeof(RectTransform),typeof(HorizontalLayoutGroup));g.layer=gameObject.layer;g.transform.SetParent(parent.transform,false);
            var l=g.GetComponent<HorizontalLayoutGroup>();l.spacing=6;l.childControlHeight=true;l.childControlWidth=true;l.childForceExpandWidth=true;l.childForceExpandHeight=false;return g;
        }
        LocText Label(GameObject parent,float height=24,float font=15,Color? color=null)
        {
            var g=Util.KInstantiateUI(LabelTemplate.gameObject,parent,false);var t=g.GetComponent<LocText>();StyleText(t,font,color??PantryPalette.Ink);
            var l=g.AddOrGet<LayoutElement>();l.minHeight=height;l.preferredHeight=-1;l.minWidth=0;l.preferredWidth=-1;l.flexibleWidth=1;l.flexibleHeight=0;l.ignoreLayout=false;g.SetActive(true);return t;
        }
        void StyleText(LocText text,float font,Color color)
        {
            // LocText.Start/RefreshText can reapply the template's white style.
            // Own both references so late initialization uses the same dark text.
            var owned=text.textStyleSetting!=null?Instantiate(text.textStyleSetting):ScriptableObject.CreateInstance<TextStyleSetting>();
            owned.sdfFont=text.font;owned.fontSize=Mathf.RoundToInt(font);owned.textColor=color;owned.enableWordWrapping=true;
            styles.Add(owned);text.key="";text.allowOverride=false;text.textStyleSetting=owned;
            text.gameObject.AddOrGet<SetTextStyleSetting>().SetStyle(owned);
            text.fontSize=font;text.color=color;text.raycastTarget=false;text.textWrappingMode=TMPro.TextWrappingModes.Normal;
        }
        KButton Button(GameObject parent,string text,System.Action action,float font=15)
        {
            bool horizontal=parent.GetComponent<HorizontalLayoutGroup>()!=null;
            var template=horizontal&&HorizontalButtonTemplate!=null?HorizontalButtonTemplate:ButtonTemplate;
            var g=Util.KInstantiateUI(template.gameObject,parent,false);var b=g.GetComponentInChildren<KButton>(true);var label=g.GetComponentInChildren<LocText>(true);
            var layout=g.AddOrGet<LayoutElement>();layout.minHeight=layout.preferredHeight=34;layout.minWidth=0;layout.preferredWidth=0;layout.flexibleWidth=1;layout.flexibleHeight=0;layout.ignoreLayout=false;layout.layoutPriority=10;
            StyleText(label,font,PantryPalette.Ink);captions[b]=label;buttonRoots[b]=g;
            if(horizontal){label.textStyleSetting.enableWordWrapping=false;label.textWrappingMode=TMPro.TextWrappingModes.NoWrap;}
            foreach(var image in g.GetComponentsInChildren<KImage>(true))
            {
                // Each clone owns its style. Never modify the shared vanilla asset.
                var style=ScriptableObject.CreateInstance<ColorStyleSetting>();style.activeColor=PantryPalette.Accent;style.inactiveColor=PantryPalette.Panel;
                style.hoverColor=Color.Lerp(PantryPalette.Panel,PantryPalette.Accent,.35f);style.disabledColor=PantryPalette.Surface;style.disabledActiveColor=PantryPalette.Surface;style.disabledhoverColor=PantryPalette.Surface;
                styles.Add(style);image.colorStyleSetting=style;image.ApplyColorStyleSetting();
            }
            b.ClearOnClick();b.onClick+=()=>{if(!built||target==null||!target.Ready||!g.activeInHierarchy||!b.isInteractable)return;action();Refresh();};Caption(b,text,true);g.SetActive(true);return b;
        }
        void Caption(KButton b,string text,bool enabled){captions[b].SetText(text);b.isInteractable=enabled;b.GetComponentInChildren<ToolTip>(true)?.SetSimpleTooltip(text);}
        void Highlight(KButton b,bool selected)
        {foreach(var image in buttonRoots[b].GetComponentsInChildren<KImage>(true))if(image.colorStyleSetting!=null){image.colorStyleSetting.inactiveColor=selected?PantryPalette.Accent:PantryPalette.Panel;image.ApplyColorStyleSetting();}}
        RectTransform Meter(GameObject parent,string meterName="GasCapacityMeter")
        {
            var track=new GameObject(meterName,typeof(RectTransform),typeof(Image),typeof(LayoutElement));track.layer=gameObject.layer;track.transform.SetParent(parent.transform,false);
            track.GetComponent<Image>().color=PantryPalette.Muted;track.GetComponent<Image>().raycastTarget=false;
            var layout=track.GetComponent<LayoutElement>();layout.minHeight=layout.preferredHeight=6;layout.flexibleHeight=0;
            var fill=new GameObject("Fill",typeof(RectTransform),typeof(Image));fill.layer=gameObject.layer;fill.transform.SetParent(track.transform,false);
            fill.GetComponent<Image>().color=PantryPalette.Accent;fill.GetComponent<Image>().raycastTarget=false;
            var rect=fill.GetComponent<RectTransform>();Stretch(rect);return rect;
        }
        GameObject drinkOverview;
        readonly Dictionary<string,LocText> badges=new Dictionary<string,LocText>();
        readonly Dictionary<string,Image> edges=new Dictionary<string,Image>();
        static void Position(GameObject obj,float left,float right,float y,float height)
        {
            obj.AddOrGet<LayoutElement>().ignoreLayout=true;
            var rect=obj.GetComponent<RectTransform>();
            rect.anchorMin=new Vector2(0,1);rect.anchorMax=Vector2.one;
            rect.offsetMin=new Vector2(left,-y-height);rect.offsetMax=new Vector2(-right,-y);
        }
        LocText CardText(GameObject parent,int y,int left)
        {
            var t=Label(parent,16,12);Position(t.gameObject,left,3,y,17);
            t.textWrappingMode=TMPro.TextWrappingModes.NoWrap;
            t.overflowMode=TMPro.TextOverflowModes.Ellipsis;t.alignment=TMPro.TextAlignmentOptions.Center;
            return t;
        }
        readonly Dictionary<string,RectTransform> progress=new Dictionary<string,RectTransform>();
        readonly Dictionary<string,ToolTip> tips=new Dictionary<string,ToolTip>();
        readonly Dictionary<string,string> descriptions=new Dictionary<string,string>();
        readonly Dictionary<string,Button> enables=new Dictionary<string,Button>(),infinite=new Dictionary<string,Button>();
        readonly Dictionary<string,KInputTextField> targetNumbers=new Dictionary<string,KInputTextField>();
        LocText enabledCount;
        ToolTip availability;
        static GameObject Block(GameObject parent,string name,float x,float y,float width,float height,bool right=false)
        {
            var g=new GameObject(name,typeof(RectTransform),typeof(Image));
            g.layer=parent.layer;g.transform.SetParent(parent.transform,false);
            var rect=g.GetComponent<RectTransform>();
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(right?1:0,1);
            rect.sizeDelta=new Vector2(width,height);rect.anchoredPosition=new Vector2(right?-x:x,-y);
            return g;
        }
        Button Control(GameObject parent,PantryGlyph.Shape shape,float x,float y,bool right,string hint,System.Action action)
        {
            var g=Block(parent,shape.ToString(),x,y,22,22,right);
            var btn=g.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic=g.GetComponent<Image>();btn.targetGraphic.color=PantryPalette.Panel;
            btn.navigation=new Navigation{mode=Navigation.Mode.None};
            var mark=new GameObject("Mark",typeof(RectTransform),typeof(PantryGlyph));
            mark.layer=g.layer;mark.transform.SetParent(g.transform,false);Stretch(mark.GetComponent<RectTransform>());
            var icon=mark.GetComponent<PantryGlyph>();icon.shape=shape;icon.raycastTarget=false;icon.color=PantryPalette.Ink;
            g.AddComponent<ToolTip>().SetSimpleTooltip(hint);
            btn.onClick.AddListener(()=>{
                if(target==null||!target.Ready||!g.activeInHierarchy||page!=1)return;
                action();Refresh();
            });
            return btn;
        }
        void TargetInput(GameObject parent,string id)
        {
            var g=Block(parent,"TargetStock",0,55,0,22);
            Position(g,27,51,55,22);g.SetActive(false);
            var viewport=new GameObject("Viewport",typeof(RectTransform),typeof(RectMask2D));
            viewport.layer=g.layer;viewport.transform.SetParent(g.transform,false);
            var rect=viewport.GetComponent<RectTransform>();Stretch(rect);
            var value=Label(viewport,22,13);Stretch(value.rectTransform);
            value.alignment=TMPro.TextAlignmentOptions.Center;value.textWrappingMode=TMPro.TextWrappingModes.NoWrap;
            value.textStyleSetting.enableWordWrapping=false;value.text="";
            var input=targetNumbers[id]=g.AddComponent<KInputTextField>();
            input.textViewport=rect;input.textComponent=value;input.targetGraphic=g.GetComponent<Image>();
            input.lineType=TMPro.TMP_InputField.LineType.SingleLine;
            input.characterValidation=TMPro.TMP_InputField.CharacterValidation.Integer;
            input.richText=false;input.characterLimit=3;input.caretColor=PantryPalette.Ink;
            PantryBuilding editing=null;
            input.onSelect.AddListener(_=>editing=target);
            input.onEndEdit.AddListener(raw=>{
                var owner=editing;editing=null;
                if(owner==null||owner!=target||!owner.Ready)return;
                int i=owner.RecipeIds.IndexOf(id);
                if(i<0)return;
                if(!input.wasCanceled&&!owner.Unlimited[i]&&PantryPanelLayout.TryStock(raw,out int amount))
                    owner.Targets[i]=amount;
                input.SetTextWithoutNotify(owner.Targets[i].ToString("0"));
                nextRefresh=0;
            });
            var capture=g.AddComponent<StockInputOwner>();
            AccessTools.Field(typeof(KInputField),"inputField").SetValue(capture,input);
            capture.activateOnSpawn=true;
            g.SetActive(true);
        }
        void AddCard(GameObject row,DrinkRecipe recipe,int index)
        {
            string id=recipe.Id;
            var root=new GameObject(id,typeof(RectTransform),typeof(Image),typeof(LayoutElement));
            root.layer=row.layer;root.transform.SetParent(row.transform,false);
            var layout=root.GetComponent<LayoutElement>();layout.minHeight=layout.preferredHeight=81;
            layout.minWidth=layout.preferredWidth=0;layout.flexibleWidth=1;
            var bg=edges[id]=root.GetComponent<Image>();
            var outline=root.AddComponent<Outline>();outline.effectColor=new Color(.61f,.16f,.36f,1);outline.effectDistance=new Vector2(1,-1);
            var icon=Block(root,"Bottle",3,2,17,25);
            var image=icon.GetComponent<Image>();image.preserveAspect=true;image.raycastTarget=false;
            image.sprite=index<4?Def.GetUISpriteFromMultiObjectAnim(Assets.GetAnim(recipe.ItemAnimation),recipe.ItemClip,true,"drink"+index):Def.GetUISprite(Assets.GetPrefab(new Tag(id))).first;
            image.enabled=image.sprite!=null;
            var title=CardText(root,5,20);Position(title.gameObject,20,26,3,22);
            title.enableAutoSizing=true;title.fontSizeMin=9;title.fontSizeMax=12;
            title.SetText("<b>"+PantryText.T(recipe.Chinese,recipe.English)+"</b>");
            badges[id]=CardText(root,27,3);badges[id].alignment=TMPro.TextAlignmentOptions.Left;
            var badgeRect=badges[id].rectTransform;badgeRect.anchorMax=badgeRect.anchorMin;
            badgeRect.offsetMin=new Vector2(3,-44);badgeRect.offsetMax=new Vector2(48,-27);
            badges[id].enableAutoSizing=true;badges[id].fontSizeMin=9;badges[id].fontSizeMax=12;
            var state=recipeStatuses[id]=CardText(root,27,49);state.alignment=TMPro.TextAlignmentOptions.Right;
            state.enableAutoSizing=true;state.fontSizeMin=9;state.fontSizeMax=12;
            progress[id]=Meter(root,"BatchProgress");Position(progress[id].parent.gameObject,4,4,46,4);
            enables[id]=Control(root,PantryGlyph.Shape.Check,3,3,true,PantryText.T("启用或暂停配方","Enable or pause"),()=>{
                int i=target.RecipeIds.IndexOf(id);target.Enabled[i]=!target.Enabled[i];});
            minus[id]=Control(root,PantryGlyph.Shape.Minus,3,55,false,PantryText.T("减少目标库存","Lower target"),()=>ChangeTarget(id,-1));
            plus[id]=Control(root,PantryGlyph.Shape.Plus,27,55,true,PantryText.T("增加目标库存","Raise target"),()=>ChangeTarget(id,1));
            infinite[id]=Control(root,PantryGlyph.Shape.Repeat,3,55,true,PantryText.T("切换持续生产","Toggle continuous production"),()=>{
                int i=target.RecipeIds.IndexOf(id);target.Unlimited[i]=!target.Unlimited[i];});
            TargetInput(root,id);
            string ingredients=$"{PantryText.T(recipe.Chinese,recipe.English)} · {recipe.Seconds:0} s · {BaiyeUnits.Mass(recipe.Mass)}\n{PantryText.T("水","Water")} {BaiyeUnits.Mass(recipe.Water)} · CO2 {BaiyeUnits.Mass(recipe.CarbonDioxide)}";
            foreach(var s in recipe.Solids)ingredients+=$"\n{PantryBuilding.Proper(s.Id)} {BaiyeUnits.Mass(s.Mass)}";
            descriptions[id]=ingredients+"\n"+EffectDescription(recipe);
            tips[id]=root.AddComponent<ToolTip>();
        }
        void Build()
        {
            if(built)return;
            size=gameObject.AddOrGet<LayoutElement>();size.minWidth=0;size.preferredWidth=300;size.minHeight=0;size.flexibleHeight=0;
            var root=gameObject.AddOrGet<VerticalLayoutGroup>();Layout(root,PantryPanelLayout.Gap);
            var navigation=Row(gameObject);var nl=navigation.AddComponent<LayoutElement>();nl.minHeight=nl.preferredHeight=PantryPanelLayout.NavigationHeight;nl.flexibleHeight=0;
            for(int n=0;n<3;n++){int selected=n;tabs[n]=Button(navigation,"",()=>{if(page!=selected){ReleaseInputs();page=selected;resetScroll=true;}});}
            var host=new GameObject("PantryScrollHost",typeof(RectTransform),typeof(Image),typeof(ScrollRect),typeof(LayoutElement));host.layer=gameObject.layer;host.transform.SetParent(transform,false);host.GetComponent<Image>().color=PantryPalette.Surface;
            scrollSize=host.GetComponent<LayoutElement>();scrollSize.minHeight=0;scrollSize.preferredHeight=240;scrollSize.flexibleHeight=0;
            var viewport=new GameObject("PantryViewport",typeof(RectTransform),typeof(Image),typeof(RectMask2D));viewport.layer=gameObject.layer;viewport.transform.SetParent(host.transform,false);viewport.GetComponent<Image>().color=PantryPalette.Surface;
            var vr=viewport.GetComponent<RectTransform>();Stretch(vr);vr.offsetMax=new Vector2(-16,0);
            var content=Group(viewport,"PantryContent");contentRect=content.GetComponent<RectTransform>();contentRect.anchorMin=new Vector2(0,1);contentRect.anchorMax=Vector2.one;contentRect.pivot=new Vector2(.5f,1);contentRect.sizeDelta=Vector2.zero;
            content.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            scroll=host.GetComponent<ScrollRect>();scroll.viewport=vr;scroll.content=contentRect;scroll.horizontal=false;scroll.vertical=true;scroll.inertia=false;scroll.scrollSensitivity=24;scroll.movementType=ScrollRect.MovementType.Clamped;
            scroll.verticalScrollbar=BuildScrollbar(host);scroll.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.Permanent;
            pages[0]=Group(content,"PreservationPage",PantryPalette.Surface);
            var header=Group(pages[0],"Preservation",PantryPalette.Ink);
            status=Label(header,36,17,Color.white);temperature=Label(header,30,23,Color.white);foodTemperature=Label(header,22,13,Color.white);
            gas=Label(header,42,14,Color.white);gasFill=Meter(header);gasBar=Label(header,20,12,PantryPalette.Accent);
            capacity=Label(header,19,14,Color.white);foodFill=Meter(header,"FoodMeter");
            drinks=Label(header,19,14,Color.white);drinkFill=Meter(header,"DrinkMeter");
            water=Label(header,19,14,Color.white);waterFill=Meter(header,"WaterMeter");
            activity=Label(header,38,13,PantryPalette.Accent);
            gasToggle=Button(pages[0],"",()=>target.AutoGas=!target.AutoGas);
            gasChoice=Button(pages[0],"",()=>gasChooserOpen=!gasChooserOpen);
            gasChooser=Group(pages[0],"GasChooser",PantryPalette.Panel);
            Label(gasChooser,24,13).SetText(PantryText.T("选择目标气体；饮料加工需要二氧化碳。","Select target gas; drinks require carbon dioxide."));
            int GasOrder(Element e)=>e.id==SimHashes.CarbonDioxide?0:e.id==SimHashes.ChlorineGas?1:e.id==SimHashes.Hydrogen?2:3;
            foreach(var e in ElementLoader.elements.Where(PantryBuilding.SupportsGas).OrderBy(GasOrder).ThenBy(e=>(int)e.id))
            {var id=e.id;gasChoices[id]=Button(gasChooser,PantryBuilding.GasName(id),()=>{if(target.SelectGas(id))gasChooserOpen=false;});}
            cancelGas=Button(pages[0],"",()=>{target.CancelGasReplacement();gasChooserOpen=false;});
            gasSupply=Label(pages[0],40,13,PantryPalette.Muted);
            Label(pages[0],48,13).SetText(PantryText.T("接入所选气体，温度不得超过50°C。换气消耗实际来气；错误或过热气体留在管内。无菌气氛不消除病菌。","Supply selected gas at 50 C or less. Replacement uses real incoming gas; wrong or hot gas stays in the pipe. Sterility does not remove germs."));
            var production=pages[1]=Group(content,"ProductionPage",PantryPalette.Surface);
            drinkOverview=Group(production,"DrinkOverview",PantryPalette.Surface);
            var top=drinkOverview.GetComponent<VerticalLayoutGroup>();top.padding=new RectOffset(4,4,2,2);top.spacing=3;
            var bar=Row(drinkOverview);
            bar.AddComponent<Image>().color=new Color(.52f,.26f,.39f);
            bar.GetComponent<HorizontalLayoutGroup>().padding=new RectOffset(5,5,0,0);
            var heading=Label(bar,23,13,Color.white);
            heading.SetText(PantryText.T("饮料加工","Production"));heading.alignment=TMPro.TextAlignmentOptions.Left;
            enabledCount=Label(bar,23,12,Color.white);
            enabledCount.alignment=TMPro.TextAlignmentOptions.Right;
            var summary=Row(drinkOverview);
            drinkToggle=Button(summary,"",()=>target.AutoDrinks=!target.AutoDrinks,12);
            var toggleLayout=buttonRoots[drinkToggle].GetComponent<LayoutElement>();
            toggleLayout.minWidth=toggleLayout.preferredWidth=82;toggleLayout.flexibleWidth=0;
            toggleLayout.minHeight=toggleLayout.preferredHeight=28;
            summary.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth=false;
            productionSummary=Label(summary,28,12,PantryPalette.Muted);
            productionSummary.enableAutoSizing=true;productionSummary.fontSizeMin=9;productionSummary.fontSizeMax=12;
            productionSummary.alignment=TMPro.TextAlignmentOptions.Center;
            productionSummary.raycastTarget=true;
            availability=productionSummary.gameObject.AddComponent<ToolTip>();
            GameObject pair=null;
            for(int n=0;n<DrinkRecipes.All.Count;n++)
            {
                if(n%2==0)pair=Row(drinkOverview);
                AddCard(pair,DrinkRecipes.All[n],n);
            }
            var settings=pages[2]=Group(content,"AdvancedPage",PantryPalette.Surface);
            Label(settings,24,16).SetText(PantryText.T("加工原料保留量","Ingredient reserves"));
            foreach(var id in new[]{"PrickleFruit","SpiceNut"})
            {
                string captured=id;Label(settings).SetText(PantryBuilding.Proper(id)+PantryText.T(" · 最低保留 kg"," · reserve kg"));var row=Row(settings);
                Button(row,PantryText.T("减少","Less"),()=>target.SetReserve(captured,Math.Max(0,target.Reserve(captured)-1)));reserves[id]=Label(row,34,19);Button(row,PantryText.T("增加","More"),()=>target.SetReserve(captured,target.Reserve(captured)+1));
            }
            accounts=Label(settings,120,13,PantryPalette.Muted);pages[1].SetActive(false);pages[2].SetActive(false);built=true;
        }
        static void Stretch(RectTransform rect){rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;}
        Scrollbar BuildScrollbar(GameObject parent)
        {
            var track=new GameObject("PantryScrollbar",typeof(RectTransform),typeof(Image),typeof(Scrollbar));track.layer=gameObject.layer;track.transform.SetParent(parent.transform,false);track.GetComponent<Image>().color=PantryPalette.Panel;
            var tr=track.GetComponent<RectTransform>();tr.anchorMin=new Vector2(1,0);tr.anchorMax=Vector2.one;tr.offsetMin=new Vector2(-12,0);tr.offsetMax=Vector2.zero;
            var area=new GameObject("SlidingArea",typeof(RectTransform));area.layer=gameObject.layer;area.transform.SetParent(track.transform,false);var ar=area.GetComponent<RectTransform>();Stretch(ar);ar.offsetMin=new Vector2(2,2);ar.offsetMax=new Vector2(-2,-2);
            var handle=new GameObject("Handle",typeof(RectTransform),typeof(Image));handle.layer=gameObject.layer;handle.transform.SetParent(area.transform,false);var hr=handle.GetComponent<RectTransform>();Stretch(hr);
            var bar=track.GetComponent<Scrollbar>();bar.direction=Scrollbar.Direction.BottomToTop;bar.handleRect=hr;bar.targetGraphic=handle.GetComponent<Image>();bar.value=1;
            var colors=bar.colors;colors.normalColor=colors.disabledColor=PantryPalette.Muted;colors.highlightedColor=colors.pressedColor=colors.selectedColor=PantryPalette.Ink;bar.colors=colors;return bar;
        }
        void ResizePanel()
        {
            var canvas=GetComponentInParent<Canvas>();var scaler=GetComponentInParent<KCanvasScaler>();
            if(scaler==null&&GameScreenManager.Instance!=null&&GameScreenManager.Instance.ssOverlayCanvas!=null)scaler=GameScreenManager.Instance.ssOverlayCanvas.GetComponent<KCanvasScaler>();
            float scale=Mathf.Max(.01f,scaler!=null?scaler.GetCanvasScale():canvas!=null?canvas.scaleFactor:1);
            Camera camera=canvas!=null&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
            var rect=GetComponent<RectTransform>();rect.GetWorldCorners(corners);float top=RectTransformUtility.WorldToScreenPoint(camera,corners[1]).y;
            // Before the first layout pass use a conservative budget; LateUpdate
            // replaces it with the actual panel position, rather than full-screen height.
            if(top<=0||top>Screen.height)top=Mathf.Max(0,Screen.height-180*scale);
            float bottom=18*scale;
            foreach(var mask in GetComponentsInParent<RectMask2D>())if(mask.isActiveAndEnabled)
            {
                mask.rectTransform.GetWorldCorners(corners);bottom=Mathf.Max(bottom,RectTransformUtility.WorldToScreenPoint(camera,corners[0]).y);top=Mathf.Min(top,RectTransformUtility.WorldToScreenPoint(camera,corners[1]).y);
            }
            float available=Mathf.Max(0,(top-bottom)/scale);
            var parent=transform.parent;var siblings=parent!=null?parent.GetComponent<VerticalLayoutGroup>():null;
            if(siblings!=null)
            {
                available-=siblings.padding.bottom;
                for(int n=transform.GetSiblingIndex()+1;n<parent.childCount;n++)
                {
                    var child=parent.GetChild(n);var layout=child.GetComponent<LayoutElement>();
                    if(!child.gameObject.activeInHierarchy||(layout!=null&&layout.ignoreLayout))continue;
                    var siblingRect=child as RectTransform;if(siblingRect!=null)available-=Mathf.Max(0,LayoutUtility.GetPreferredHeight(siblingRect))+siblings.spacing;
                }
            }
            float height=PantryPanelLayout.Height(available,LayoutUtility.GetPreferredHeight(contentRect));
            if(Mathf.Abs(size.preferredHeight-height)<.5f && Mathf.Abs(scrollSize.preferredHeight-Mathf.Max(0,height-PantryPanelLayout.ChromeHeight))<.5f)return;
            size.preferredHeight=height;scrollSize.preferredHeight=Mathf.Max(0,height-PantryPanelLayout.ChromeHeight);LayoutRebuilder.MarkLayoutForRebuild(rect);
        }
        void ChangeTarget(string id,float step){int n=target.RecipeIds.IndexOf(id);if(target.Unlimited[n])return;target.Targets[n]=Math.Max(0,Math.Min(500,target.Targets[n]+step));}
        public static string EffectDescription(DrinkRecipe r)
        {
            switch(r.Id)
            {
                case "BaiyeChilledSoda":return PantryText.T("士气 +1 · 压力 −5%/周期\n持续 0.5 周期","Morale +1 · stress -5%/cycle\nLasts 0.5 cycles");
                case "BaiyeBerrySoda":return PantryText.T("士气 +3 · 压力 −10%/周期\n持续 0.75 周期","Morale +3 · stress -10%/cycle\nLasts 0.75 cycles");
                case "BaiyePepperSoda":return PantryText.T("运动 +2 · 操作 +2\n持续 0.5 周期","Athletics +2 · machinery +2\nLasts 0.5 cycles");
                case "BaiyeEnergySoda":return PantryText.T("操作/建造/挖掘/运动 +3，持续 0.3 周期\n随后操作/运动 −1，持续 0.15 周期","Machinery/construction/digging/athletics +3 for 0.3 cycles\nThen machinery/athletics -1 for 0.15 cycles");
                default:return PantryText.T("饮用后获得对应配方效果。","Applies the registered recipe effect.");
            }
        }
        void Refresh()
        {
            if(!built||target==null||!target.Ready)return;var b=target;
            string[] names={PantryText.T("保鲜","Preserve"),PantryText.T("饮料","Drinks"),PantryText.T("高级","Advanced")};
            for(int n=0;n<pages.Length;n++)
            {
                pages[n].SetActive(page==n);Caption(tabs[n],page==n?"<b>"+names[n]+"</b>":names[n],true);
                Highlight(tabs[n],page==n);
            }
            status.SetText(b.PreservationStatus);temperature.SetText($"{b.InternalK-273.15f:0.#}°C <size=13>{PantryText.T("目标 −22°C","target -22°C")}</size>");
            foodTemperature.SetText(b.WarmestFoodK.HasValue?$"{PantryText.T("最暖食品","Warmest food")} {b.WarmestFoodK.Value-273.15f:0.#}°C":PantryText.T("食品仓为空或没有易腐食品","No perishable food stored"));
            string name=PantryBuilding.GasName((SimHashes)b.SelectedGas);
            string stored=b.Gas.MassStored()>.0001f?PantryBuilding.GasName(b.StoredGas):PantryText.T("空罐","Empty");
            bool mixed=b.Gas.items.Where(g=>g!=null).Select(g=>g.GetComponent<PrimaryElement>().ElementID).Distinct().Count()>1;
            gas.SetText($"{PantryText.T("当前","Current")} {stored}{(mixed?PantryText.T("（混合）"," (mixed)"):"")} {BaiyeUnits.Mass(b.Gas.MassStored())} / 2 kg\n{PantryText.T("目标","Target")} {name}");
            gasFill.anchorMax=new Vector2(Mathf.Clamp01(b.Gas.MassStored()/PantryRules.GasCapacity),1);
            gasBar.SetText(b.Replacing?$"{PantryText.T("目标气体比例","Target gas ratio")} {b.GasRatio:P0} · {PantryText.T("等待或正在置换","pending/replacing")}":PantryText.T("气体储量","Gas storage")+$" {b.Gas.MassStored()/PantryRules.GasCapacity:P0}");
            float foodKg=b.Food.MassStored(),drinkKg=b.DrinkMass,waterKg=b.Water.MassStored();
            capacity.SetText($"{PantryText.T("食品","Food")}   {BaiyeUnits.Mass(foodKg)} / 500 kg");
            drinks.SetText($"{PantryText.T("饮料","Drinks")}   {BaiyeUnits.Mass(drinkKg)} / 50 kg");
            water.SetText($"{PantryText.T("水","Water")}   {BaiyeUnits.Mass(waterKg)} / 20 kg");
            foodFill.anchorMax=new Vector2(Mathf.Clamp01(foodKg/PantryRules.FoodCapacity),1);
            drinkFill.anchorMax=new Vector2(Mathf.Clamp01(drinkKg/PantryRules.DrinkCapacity),1);
            waterFill.anchorMax=new Vector2(Mathf.Clamp01(waterKg/PantryRules.WaterCapacity),1);
            activity.SetText(b.StopReason!=""?PantryText.T("设备停机：","Stopped: ")+b.StopReason:$"{(b.Cooling?PantryText.T("主动降温","Cooling"):PantryText.T("恒温维护","Temperature control"))} · {BaiyeUnits.Power(b.LastWatts)}\n{PantryText.T("排热","Heat")} {BaiyeUnits.Heat(b.LastHeatKW)}");
            productionSummary.SetText($"{PantryText.T("饮料","Drinks")} {BaiyeUnits.Mass(b.DrinkMass)} / 50 kg · {PantryText.T("水","Water")} {BaiyeUnits.Mass(b.Water.MassStored())} / 20 kg");
            if(page==1)
            {
                availability.SetSimpleTooltip(b.GetComponent<PantryDrinkWorkable>().Describe());
                int count=0;
                foreach(var r in DrinkRecipes.All)
                {
                    string id=r.Id;int i=b.RecipeIds.IndexOf(id);
                    if(i<0)continue;
                    bool on=b.Enabled[i],repeat=b.Unlimited[i],pending=b.Pending==r;
                    if(on)count++;
                    string stock=repeat?PantryText.T("不限","Max"):b.Targets[i].ToString("0");
                    badges[id].SetText($"<color={(on?"#096254":"#556274")}>{b.Servings(r):0}/{stock}</color>");
                    var state=recipeStatuses[id];
                    state.SetText(on?b.RecipeStatus(r,true):PantryText.T("已暂停","Paused"));
                    state.color=!on?PantryPalette.Muted:pending?new Color(.03f,.42f,.33f):
                        !repeat&&b.Servings(r)>=b.Targets[i]?PantryPalette.Ink:PantryPalette.Warning;
                    var edge=edges[id];edge.color=!on?PantryPalette.Panel:pending?new Color(1,.95f,.97f):Color.white;
                    edge.GetComponent<Outline>().enabled=pending&&on;
                    progress[id].parent.gameObject.SetActive(pending);
                    progress[id].anchorMax=new Vector2(pending?Mathf.Clamp01(b.Progress/r.Seconds):0,1);
                    enables[id].GetComponentInChildren<PantryGlyph>(true).enabled=on;
                    infinite[id].targetGraphic.color=repeat?new Color(.07f,.53f,.36f):PantryPalette.Muted;
                    infinite[id].GetComponentInChildren<PantryGlyph>().color=Color.white;
                    var input=targetNumbers[id];
                    input.interactable=!repeat;
                    if(!input.isFocused&&input.text!=stock)input.SetTextWithoutNotify(stock);
                    minus[id].interactable=!repeat&&b.Targets[i]>0;
                    plus[id].interactable=!repeat&&b.Targets[i]<500;
                    tips[id].SetSimpleTooltip(descriptions[id]+"\n"+b.RecipeStatus(r));
                }
                enabledCount.SetText(PantryText.T("已启用 ","Enabled ")+count+"/"+DrinkRecipes.All.Count);
                Caption(drinkToggle,PantryText.T("自动加工","Auto")+(b.AutoDrinks?PantryText.T(" 开"," on"):PantryText.T(" 关"," off")),true);
            }
            Caption(gasToggle,PantryText.T("自动补气：","Auto gas: ")+(b.AutoGas?PantryText.T("开","on"):PantryText.T("关","off")),true);
            Caption(gasChoice,gasChooserOpen?PantryText.T("收起气体选择","Hide gas selection"):PantryText.T("选择保鲜气体","Select preservation gas"),true);
            gasChooser.SetActive(gasChooserOpen);
            foreach(var pair in gasChoices){Caption(pair.Value,PantryBuilding.GasName(pair.Key)+(b.SelectedGas==(int)pair.Key?PantryText.T(" · 已选"," · selected"):""),true);Highlight(pair.Value,b.SelectedGas==(int)pair.Key);}
            Caption(cancelGas,PantryText.T("取消更换：恢复旧气体目标","Cancel change: restore old gas target"),b.CanCancelGasReplacement);buttonRoots[cancelGas].SetActive(b.Replacing);
            gasSupply.SetText(b.GasSupplyStatus);
            foreach(var id in reserves.Keys)reserves[id].SetText(b.Reserve(id).ToString("0"));
            accounts.SetText($"{PantryText.T("水缓存","Water buffer")} {BaiyeUnits.Mass(b.Water.MassStored())} / 20 kg\n{PantryText.T("配方 CO2","Recipe CO2")} {BaiyeUnits.Mass(b.RecipeGasUsed)}\n{PantryText.T("密封损耗","Seal loss")} {BaiyeUnits.Mass(b.SealGasUsed)}\n{PantryText.T("气氛置换消耗","Replacement loss")} {BaiyeUnits.Mass(b.PurgeGasUsed)}\n{PantryText.T("实际耗电","Paid energy")} {BaiyeUnits.Energy(b.ElectricalJoules)}");
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);ResizePanel();
        }
    }
    [HarmonyPatch(typeof(DetailsScreen),"OnPrefabInit")]
    internal static class PantryScreenRegistration
    {
        static void Postfix(DetailsScreen __instance)
        {
            var list=(List<DetailsScreen.SideScreenRef>)AccessTools.Field(typeof(DetailsScreen),"sideScreens").GetValue(__instance);
            if(list.Any(s=>s.screenPrefab is PantrySideScreen))return;
            var template=list.Select(s=>s.screenPrefab).OfType<ButtonMenuSideScreen>().FirstOrDefault();var tab=__instance.GetTabOfType(DetailsScreen.SidescreenTabTypes.Config);
            if(template==null||tab?.bodyInstance==null){Debug.LogWarning("[BaiyeCryogenicPantry] Native UI templates unavailable");return;}
            var go=new GameObject("BaiyePantrySettings",typeof(RectTransform),typeof(LayoutElement));go.SetActive(false);go.layer=template.gameObject.layer;go.transform.SetParent(tab.bodyInstance.transform,false);
            var screen=go.AddComponent<PantrySideScreen>();screen.ContentContainer=go;screen.ButtonTemplate=template.buttonPrefab;screen.HorizontalButtonTemplate=template.horizontalButtonPrefab;screen.LabelTemplate=template.buttonPrefab.GetComponentInChildren<LocText>(true);
            list.Add(new DetailsScreen.SideScreenRef{name="BaiyePantrySettings",screenPrefab=screen,screenInstance=screen,tab=DetailsScreen.SidescreenTabTypes.Config});
        }
    }
}
