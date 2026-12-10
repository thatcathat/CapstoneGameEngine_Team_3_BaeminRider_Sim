using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeliveryRider.Editor
{
    public static class ReceiptTitleInstaller
    {
        private const string TitlePath = "Assets/_Game/Scenes/TitleScene.unity";
        private const string GamePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string Art = "Assets/_Game/Art/UI/TitleReceipt/";
        private static readonly Color Ink = new Color32(38,59,52,255), Paper = new Color32(255,251,239,255), Muted = new Color32(116,129,105,255);
        private static TMP_FontAsset body, display;
        private static Sprite rounded;

        [MenuItem("Delivery Rider/Apply Receipt Title")]
        public static void Apply() => Debug.Log(Install());

        public static string Install()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlaying || EditorApplication.isCompiling || scene.path != TitlePath || scene.isDirty)
                throw new InvalidOperationException("Open the saved title scene in edit mode.");
            ImportArt();
            body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Game/Art/Fonts/PrototypeKoreanRegular.asset");
            display = Resources.Load<TMP_FontAsset>("DeliveryCartoonDisplay");
            rounded = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Art/UI/RoundedCard.png");
            if (body == null || display == null || rounded == null) throw new InvalidOperationException("Missing existing UI resources.");
            var title = scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<TitleUI>(true)).Single();
            var titleData = new SerializedObject(title);
            var start = (Button)titleData.FindProperty("startButton").objectReferenceValue;
            var resume = (Button)titleData.FindProperty("continueButton").objectReferenceValue;
            var quit = (Button)titleData.FindProperty("quitButton").objectReferenceValue;
            var day = (TMP_Text)titleData.FindProperty("startDayLabel").objectReferenceValue;
            var canvas = title.GetComponent<Canvas>();
            if (canvas == null) throw new InvalidOperationException("Title controller must remain on its UI canvas.");
            foreach (var part in new Component[]{start,resume,quit,day}) part.transform.SetParent(canvas.transform,false);
            var old = canvas.transform.Find("ReceiptTitle"); if (old != null) Object.DestroyImmediate(old.gameObject);
            foreach (Transform child in canvas.transform)
                if(child!=start.transform&&child!=resume.transform&&child!=quit.transform&&child!=day.transform) child.gameObject.SetActive(false);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 10;
            var scaler=canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1f;
            var view=title.GetComponent<TitleReceiptView>()??title.gameObject.AddComponent<TitleReceiptView>();
            var fields=new Dictionary<string,Object>();
            var background=BuildEnvironment(scene);
            fields["background"]=background;

            var root=Rect("ReceiptTitle",canvas.transform);Stretch(root);
            var receipt=Rect("Receipt",root);Box(receipt,new Vector2(0,.5f),new Vector2(368,14),new Vector2(620,948));
            receipt.pivot=new Vector2(.5f,.5f);
            receipt.localRotation=Quaternion.Euler(0,0,1.25f);fields["receipt"]=receipt;fields["canvasArea"]=(RectTransform)canvas.transform;
            var shadow=Image("HardShadow",receipt,Asset("ReceiptPaper"),new Color32(38,59,52,48));Stretch(shadow.rectTransform);shadow.rectTransform.anchoredPosition=new Vector2(10,-12);
            var paper=Image("Paper",receipt,Asset("ReceiptPaper"),Paper);Stretch(paper.rectTransform);
            Icon("Store",receipt,AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Art/UI/DeliveryIcons/Store.png"),new Vector2(48,-48),new Vector2(24,24),Ink);
            Label("Shop",receipt,"골목 배달 센터",16,Ink,72,-35,300,30);
            Label("Open",receipt,"● 영업 중",13,Muted,460,-36,112,28,TextAlignmentOptions.Right);
            Label("ReceiptType",receipt,"DELIVERY RECEIPT",13,Muted,44,-82,300,22);
            fields["receiptNumber"]=Label("Number",receipt,"NO. 0001",13,Muted,414,-82,162,22,TextAlignmentOptions.Right);
            Label("Genre",receipt,"배달 시뮬레이터",15,Muted,44,-132,390,28);
            Label("Today",receipt,"오늘도",88,Ink,38,-161,490,112,TextAlignmentOptions.Left,true);
            Label("DeliveryAccent",receipt,"배달",126,new Color32(162,226,193,255),48,-271,330,153,TextAlignmentOptions.Left,true);
            Label("Delivery",receipt,"배달",126,Ink,44,-267,330,153,TextAlignmentOptions.Left,true);
            var bang=Label("Bang",receipt,"!",126,new Color32(202,131,81,255),288,-266,68,153,TextAlignmentOptions.Left,true);
            bang.rectTransform.localRotation=Quaternion.Euler(0,0,-8);
            var stamp=Rect("WaitingStamp",receipt);Box(stamp,new Vector2(0,1),new Vector2(516,-320),new Vector2(96,96));stamp.pivot=new Vector2(.5f,.5f);stamp.localRotation=Quaternion.Euler(0,0,-13);
            var ring=Image("Ring",stamp,Asset("Stamp"),new Color32(113,134,107,210));Stretch(ring.rectTransform);
            Icon("Bag",stamp,Asset("Bag"),new Vector2(30,-18),new Vector2(35,35),new Color32(113,134,107,210));
            Label("StampText",stamp,"배달 대기",13,Muted,8,-55,80,22,TextAlignmentOptions.Center);
            Label("Tagline",receipt,"평범한 골목, 평범하지 않은 배달.",15,Muted,44,-433,532,30);
            Rule(receipt,484,44,532);
            Label("DistrictLabel",receipt,"출발 동네",15,Muted,44,-510,200,27);
            fields["district"]=Label("District",receipt,"명지대 확장 구역",16,Ink,254,-510,322,27,TextAlignmentOptions.Right);
            Label("DebtLabel",receipt,"미납 금액",15,Muted,44,-552,200,30);
            fields["debt"]=Label("Debt",receipt,"95,000<size=45%> 원</size>",29,Ink,264,-542,312,47,TextAlignmentOptions.Right);

            MainButton(start,receipt,610,80,CartoonUiStyle.Mint,"01","새 배달 시작",true);
            MainButton(resume,receipt,710,80,Paper,"02","이어서 배달",false);
            fields["continueCaption"]=Label("SaveCaption",(RectTransform)resume.transform,"저장된 배달 기록이 없어요",12,Muted,61,-45,390,23);
            var settings=Button("Settings",receipt,"설정",Paper,16);Plain(settings);
            Box((RectTransform)settings.transform,new Vector2(0,1),new Vector2(44,-802),new Vector2(249,45));
            var settingsText=settings.GetComponentInChildren<TMP_Text>();StyleText(settingsText,16,Muted,false);settingsText.rectTransform.offsetMin=new Vector2(25,0);
            Icon("Gear",(RectTransform)settings.transform,Asset("Gear"),new Vector2(76,-12),new Vector2(18,18),Muted);
            fields["settingsButton"]=settings;
            Plain(quit);quit.transform.SetParent(receipt,false);Box((RectTransform)quit.transform,new Vector2(0,1),new Vector2(327,-802),new Vector2(249,45));
            ClearChildren(quit.transform);var quitLabel=Text("Label",quit.transform,"퇴근하기",16,Muted);Stretch(quitLabel.rectTransform);quitLabel.alignment=TextAlignmentOptions.Center;quitLabel.rectTransform.offsetMin=new Vector2(25,0);
            Icon("Exit",(RectTransform)quit.transform,Asset("Exit"),new Vector2(67,-12),new Vector2(18,18),Muted);
            Rule(receipt,864,44,532);
            Icon("Barcode",receipt,Asset("Barcode"),new Vector2(62,-878),new Vector2(496,29),Ink);
            Label("Thanks",receipt,"오늘도 잘 부탁드립니다.",12,Muted,44,-910,532,20,TextAlignmentOptions.Center);
            // The long original test-day label becomes the receipt's own short date.
            day.transform.SetParent(receipt,false);StyleText(day,11,Muted,false);day.text="DAY 01";day.alignment=TextAlignmentOptions.Right;
            Box(day.rectTransform,new Vector2(0,1),new Vector2(466,-918),new Vector2(110,20));fields["dayLabel"]=day;
            var hint=Panel("KeyboardHint",root,Paper,false);Box(hint.rectTransform,Vector2.zero,new Vector2(368,34),new Vector2(380,30));hint.rectTransform.pivot=new Vector2(.5f,.5f);
            var hintText=Text("Keys",hint.transform,"↑ ↓ 선택   ·   Enter 확인   ·   Esc 뒤로",13,Muted);Stretch(hintText.rectTransform);hintText.alignment=TextAlignmentOptions.Center;fields["keyboardHint"]=hint.rectTransform;
            BuildLocation(root,fields);
            BuildSettings(root,fields);
            BuildQuit(root,fields);
            var viewData=new SerializedObject(view);
            foreach(var pair in fields)viewData.FindProperty(pair.Key).objectReferenceValue=pair.Value;
            viewData.ApplyModifiedPropertiesWithoutUndo();
            titleData.Update();titleData.FindProperty("receiptView").objectReferenceValue=view;titleData.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(title);EditorUtility.SetDirty(view);
            EditorSceneManager.MarkSceneDirty(scene);Undo.FlushUndoRecordObjects();
            if(!EditorSceneManager.SaveScene(scene))throw new InvalidOperationException("Could not save title scene.");
            return Newtonsoft.Json.JsonConvert.SerializeObject(new{applied=true,scene=scene.path,liveEnvironment=true,backgroundRenderers=scene.GetRootGameObjects().First(g=>g.name=="TitleNeighborhood").GetComponentsInChildren<MeshRenderer>(true).Length,uiFields=fields.Count});
        }

        private static void BuildLocation(RectTransform root,Dictionary<string,Object> fields)
        {
            var card=Panel("NeighborhoodLabel",root,Paper,false);Box(card.rectTransform,new Vector2(1,0),new Vector2(-72,76),new Vector2(260,80));card.rectTransform.pivot=new Vector2(1,0);
            var badge=Panel("PinPlate",card.transform,CartoonUiStyle.Yellow,false);Box(badge.rectTransform,new Vector2(0,1),new Vector2(14,-14),new Vector2(48,48));
            Icon("Pin",badge.rectTransform,Asset("Pin"),new Vector2(11,-11),new Vector2(26,26),Ink);
            fields["backgroundLabel"]=Label("ShotLabel",card.rectTransform,"사거리의 아침",12,Muted,78,-15,165,23);
            Label("Location",card.rectTransform,"명지대 앞",19,Ink,78,-40,165,29);
        }

        private static void BuildSettings(RectTransform root,Dictionary<string,Object> fields)
        {
            var modal=Modal("SettingsPanel",root,new Vector2(620,872),out var card);fields["settingsPanel"]=modal.gameObject;
            Label("Kicker",card,"골목 배달 센터 / 환경 설정",13,Muted,34,-28,470,25);
            Label("Title",card,"배달 환경 설정",40,Ink,34,-74,530,62,TextAlignmentOptions.Left,true);
            Label("Subtitle",card,"내 페이스대로 준비하고 출발해요.",15,Muted,34,-139,530,28);Rule(card,181,34,552);
            fields["settingsClose"]=CloseButton(card,new Vector2(550,-24));
            SliderRow(card,"Bgm","배경 음악",208,0,100,GameSettings.DefaultAudioPercent,fields,"bgmVolume","bgmVolumeValue");
            SliderRow(card,"Sfx","효과음",300,0,100,GameSettings.DefaultAudioPercent,fields,"sfxVolume","sfxVolumeValue");
            SliderRow(card,"Sensitivity","마우스 감도",392,25,200,100,fields,"sensitivity","sensitivityValue");
            SliderRow(card,"Shake","흔들림 세기",484,0,100,100,fields,"shake","shakeValue");
            ChoiceRow(card,"Screen","화면 모드","전체 화면",578,fields,"screenButton","screenChoice");
            ChoiceRow(card,"Motion","배경 카메라 이동","켜짐",640,fields,"motionButton","motionChoice");
            ChoiceRow(card,"District","출발 동네","명지대 확장 구역",702,fields,"districtButton","districtChoice");
            var done=Button("Done",card,"설정 완료  →",CartoonUiStyle.Mint,24);Box((RectTransform)done.transform,new Vector2(0,1),new Vector2(34,-790),new Vector2(552,56));
            fields["settingsDone"]=done;
            modal.gameObject.SetActive(false);
        }

        private static void BuildQuit(RectTransform root,Dictionary<string,Object> fields)
        {
            var modal=Modal("QuitPanel",root,new Vector2(560,300),out var card);fields["quitPanel"]=modal.gameObject;
            Label("Kicker",card,"영업 마감 안내",13,Muted,34,-28,450,25);
            Label("Title",card,"이제 퇴근할까요?",38,Ink,34,-76,480,60,TextAlignmentOptions.Left,true);
            Label("Subtitle",card,"골목은 잠시 쉬고 있을게요.",15,Muted,34,-140,480,28);
            var cancel=Button("Cancel",card,"조금 더 있기",Paper,20);Box((RectTransform)cancel.transform,new Vector2(0,1),new Vector2(34,-216),new Vector2(236,54));
            var confirm=Button("Confirm",card,"퇴근하기  →",CartoonUiStyle.Mint,20);Box((RectTransform)confirm.transform,new Vector2(0,1),new Vector2(290,-216),new Vector2(236,54));
            fields["quitCancel"]=cancel;fields["quitConfirm"]=confirm;modal.gameObject.SetActive(false);
        }

        private static void SliderRow(RectTransform parent,string name,string caption,float top,float min,float max,float initial,Dictionary<string,Object> fields,string sliderField,string valueField)
        {
            Label(name+"Label",parent,caption,18,Ink,34,-top,380,30);
            fields[valueField]=Label(name+"Value",parent,initial+"%",16,Muted,454,-top,132,30,TextAlignmentOptions.Right);
            var rect=Rect(name+"Slider",parent);Box(rect,new Vector2(0,1),new Vector2(34,-top-38),new Vector2(552,25));
            var hit=rect.gameObject.AddComponent<Image>();hit.color=Color.clear;hit.raycastTarget=true;
            var track=Panel("Track",rect,new Color32(217,225,203,255),false);Stretch(track.rectTransform);track.rectTransform.offsetMin=new Vector2(0,9);track.rectTransform.offsetMax=new Vector2(0,-9);
            var fill=Panel("Fill",rect,CartoonUiStyle.Mint,false);Stretch(fill.rectTransform);fill.rectTransform.offsetMin=new Vector2(0,9);fill.rectTransform.offsetMax=new Vector2(0,-9);
            var handle=Panel("Handle",rect,Paper,false);Box(handle.rectTransform,new Vector2(.5f,.5f),Vector2.zero,new Vector2(22,22));handle.rectTransform.pivot=new Vector2(.5f,.5f);CartoonUiStyle.Frame(handle,false,1.5f);
            var slider=rect.gameObject.AddComponent<Slider>();slider.minValue=min;slider.maxValue=max;slider.wholeNumbers=true;slider.fillRect=fill.rectTransform;slider.handleRect=handle.rectTransform;slider.targetGraphic=handle;slider.value=initial;fields[sliderField]=slider;
        }

        private static void ChoiceRow(RectTransform parent,string name,string caption,string initial,float top,Dictionary<string,Object> fields,string buttonField,string labelField)
        {
            Label(name+"Label",parent,caption,16,Ink,34,-top,272,46);
            var button=Button(name+"Choice",parent,initial,Paper,16);Box((RectTransform)button.transform,new Vector2(0,1),new Vector2(326,-top),new Vector2(260,44));
            fields[buttonField]=button;fields[labelField]=button.GetComponentInChildren<TMP_Text>(true);
        }

        private static RectTransform Modal(string name,Transform root,Vector2 size,out RectTransform card)
        {
            var dim=Image(name,root,null,new Color(0.1f,.17f,.13f,.65f));Stretch(dim.rectTransform);dim.raycastTarget=true;
            var panel=Panel("Card",dim.transform,Paper,true);card=panel.rectTransform;Box(card,new Vector2(.5f,.5f),Vector2.zero,size);card.pivot=new Vector2(.5f,.5f);
            return dim.rectTransform;
        }

        private static Button CloseButton(RectTransform parent,Vector2 at)
        {
            var button=Button("Close",parent,"",Paper,16);Box((RectTransform)button.transform,new Vector2(0,1),at,new Vector2(36,36));Plain(button);
            Icon("Close",(RectTransform)button.transform,Asset("Close"),new Vector2(7,-7),new Vector2(22,22),Ink);return button;
        }

        private static void MainButton(Button button,RectTransform parent,float top,float height,Color color,string number,string title,bool main)
        {
            button.transform.SetParent(parent,false);ClearChildren(button.transform);Box((RectTransform)button.transform,new Vector2(0,1),new Vector2(44,-top),new Vector2(532,height));
            var image=button.GetComponent<Image>();image.sprite=rounded;image.type=UnityEngine.UI.Image.Type.Sliced;image.pixelsPerUnitMultiplier=6f;image.color=color;image.raycastTarget=true;CartoonUiStyle.Button(button);
            Label("Number",(RectTransform)button.transform,number,13,Muted,20,-25,30,25);
            Label("Label",(RectTransform)button.transform,title,main?29:25,Ink,61,main?-15:-10,396,45,TextAlignmentOptions.Left,true);
            Icon("Arrow",(RectTransform)button.transform,Asset("Arrow"),new Vector2(482,-27),new Vector2(25,25),Ink);
        }

        private static void Plain(Button button)
        {
            foreach(var effect in button.GetComponents<Shadow>())Object.DestroyImmediate(effect);
            var image=button.GetComponent<Image>();image.color=Color.clear;image.raycastTarget=true;
        }
        private static RectTransform Rect(string name,Transform parent){var go=new GameObject(name,typeof(RectTransform)){layer=LayerMask.NameToLayer("UI")};go.transform.SetParent(parent,false);return(RectTransform)go.transform;}
        private static Image Image(string name,Transform parent,Sprite sprite,Color color){var image=Rect(name,parent).gameObject.AddComponent<Image>();image.sprite=sprite;image.color=color;image.raycastTarget=false;return image;}
        private static Image Panel(string name,Transform parent,Color color,bool framed){var image=Image(name,parent,rounded,color);image.type=UnityEngine.UI.Image.Type.Sliced;image.pixelsPerUnitMultiplier=5f;if(framed)CartoonUiStyle.Frame(image);return image;}
        private static Button Button(string name,Transform parent,string caption,Color color,float fontSize){var image=Panel(name,parent,color,true);image.raycastTarget=true;var button=image.gameObject.AddComponent<Button>();button.targetGraphic=image;CartoonUiStyle.Button(button);var text=Text("Label",image.transform,caption,fontSize,Ink);text.alignment=TextAlignmentOptions.Center;Stretch(text.rectTransform,4);CartoonUiStyle.Display(text);text.overflowMode=TextOverflowModes.Overflow;return button;}
        private static TMP_Text Text(string name,Transform parent,string caption,float size,Color color){var text=Rect(name,parent).gameObject.AddComponent<TextMeshProUGUI>();text.text=caption;StyleText(text,size,color,false);return text;}
        private static void StyleText(TMP_Text text,float size,Color color,bool headline){text.font=headline?display:body;text.fontSize=size;text.fontStyle=FontStyles.Normal;text.color=color;text.textWrappingMode=TextWrappingModes.NoWrap;text.overflowMode=headline?TextOverflowModes.Overflow:TextOverflowModes.Ellipsis;text.raycastTarget=false;}
        private static TMP_Text Label(string name,RectTransform parent,string caption,float size,Color color,float x,float y,float width,float height,TextAlignmentOptions align=TextAlignmentOptions.Left,bool headline=false){var text=Text(name,parent,caption,size,color);StyleText(text,size,color,headline);text.alignment=align;Box(text.rectTransform,new Vector2(0,1),new Vector2(x,y),new Vector2(width,height));return text;}
        private static void Icon(string name,RectTransform parent,Sprite sprite,Vector2 at,Vector2 size,Color color){var image=Image(name,parent,sprite,color);Box(image.rectTransform,new Vector2(0,1),at,size);}
        private static void Rule(RectTransform parent,float top,float x,float width){for(float at=0;at<width;at+=12){var dash=Image("Dash",parent,null,new Color32(168,174,155,255));Box(dash.rectTransform,new Vector2(0,1),new Vector2(x+at,-top),new Vector2(Mathf.Min(7,width-at),1));}}
        private static void ClearChildren(Transform parent){for(int i=parent.childCount-1;i>=0;i--)Object.DestroyImmediate(parent.GetChild(i).gameObject);}
        private static Sprite Asset(string name)=>AssetDatabase.LoadAssetAtPath<Sprite>(Art+name+".png");
        private static void Box(RectTransform rect,Vector2 anchor,Vector2 at,Vector2 size){rect.anchorMin=rect.anchorMax=rect.pivot=anchor;rect.anchoredPosition=at;rect.sizeDelta=size;}
        private static void Stretch(RectTransform rect,float inset=0){rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=Vector2.one*inset;rect.offsetMax=-Vector2.one*inset;}
        private static void ImportArt(){foreach(var guid in AssetDatabase.FindAssets("t:Texture2D",new[]{Art.TrimEnd('/')})){string path=AssetDatabase.GUIDToAssetPath(guid);var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.textureType=TextureImporterType.Sprite;importer.spriteImportMode=SpriteImportMode.Single;importer.mipmapEnabled=false;importer.alphaIsTransparency=true;importer.npotScale=TextureImporterNPOTScale.None;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.maxTextureSize=2048;importer.SaveAndReimport();}}

        private static TitleEnvironmentCamera BuildEnvironment(Scene scene)
        {
            foreach(string name in new[]{"TitleNeighborhood","TitleBackgroundBlend","TitleIncomingCamera"}){var old=scene.GetRootGameObjects().FirstOrDefault(g=>g.name==name);if(old!=null)Object.DestroyImmediate(old);}
            var root=new GameObject("TitleNeighborhood");SceneManager.MoveGameObjectToScene(root,scene);
            var source=SceneManager.GetSceneByPath(GamePath);bool opened=!source.IsValid()||!source.isLoaded;if(opened)source=EditorSceneManager.OpenScene(GamePath,OpenSceneMode.Additive);
            try
            {
                foreach(string name in new[]{"MyeongjiMap","MyeongjiMapExpansion","BoundaryBuildings"})
                {
                    var original=source.GetRootGameObjects().Single(g=>g.name==name);
                    var clone=Object.Instantiate(original);clone.name=name;SceneManager.MoveGameObjectToScene(clone,scene);clone.transform.SetParent(root.transform,true);
                    foreach(var component in clone.GetComponentsInChildren<Component>(true))
                    {
                        if(component==null||component is Transform||component is MeshFilter||component is MeshRenderer||component is Light||component is LODGroup)continue;
                        Object.DestroyImmediate(component);
                    }
                    foreach(var filter in clone.GetComponentsInChildren<MeshFilter>(true))
                        if(filter.sharedMesh!=null&&!AssetDatabase.Contains(filter.sharedMesh))throw new InvalidOperationException("Background mesh must use the game's saved asset: "+filter.name);
                }
            }
            finally{if(opened)EditorSceneManager.CloseScene(source,true);SceneManager.SetActiveScene(scene);}
            EnsureFolder("Assets/_Game/Prefabs/UI");
            PrefabUtility.SaveAsPrefabAssetAndConnect(root,"Assets/_Game/Prefabs/UI/TitleNeighborhood.prefab",InteractionMode.AutomatedAction);
            var sunObject=new GameObject("TitleSun");SceneManager.MoveGameObjectToScene(sunObject,scene);sunObject.transform.SetParent(root.transform,false);
            var sun=sunObject.AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.35f;sun.color=new Color(1,.96f,.86f);sun.shadows=LightShadows.Soft;sun.shadowBias=.08f;sun.transform.rotation=Quaternion.Euler(45,-35,0);
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.72f,.76f,.76f);RenderSettings.fog=false;RenderSettings.sun=sun;
            var main=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Camera>(true)).First(c=>c.CompareTag("MainCamera"));
            main.enabled=true;main.clearFlags=CameraClearFlags.SolidColor;main.backgroundColor=new Color32(180,209,217,255);main.cullingMask=~(1<<LayerMask.NameToLayer("UI"));main.depth=0;main.farClipPlane=500;main.nearClipPlane=.1f;main.orthographic=false;
            main.GetUniversalAdditionalCameraData().renderPostProcessing=false;
            var incomingObject=new GameObject("TitleIncomingCamera");SceneManager.MoveGameObjectToScene(incomingObject,scene);var incoming=incomingObject.AddComponent<Camera>();incoming.CopyFrom(main);incoming.enabled=false;incoming.depth=-2;incoming.GetUniversalAdditionalCameraData().renderPostProcessing=false;
            var blendRoot=new GameObject("TitleBackgroundBlend",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));SceneManager.MoveGameObjectToScene(blendRoot,scene);
            var blendCanvas=blendRoot.GetComponent<Canvas>();blendCanvas.renderMode=RenderMode.ScreenSpaceOverlay;blendCanvas.sortingOrder=0;
            var transition=Rect("Blend",blendRoot.transform).gameObject.AddComponent<RawImage>();Stretch(transition.rectTransform);transition.raycastTarget=false;transition.enabled=false;
            var controller=main.GetComponent<TitleEnvironmentCamera>()??main.gameObject.AddComponent<TitleEnvironmentCamera>();
            var data=new SerializedObject(controller);data.FindProperty("viewCamera").objectReferenceValue=main;data.FindProperty("incomingCamera").objectReferenceValue=incoming;data.FindProperty("transitionImage").objectReferenceValue=transition;
            var shots=new[]{
                new TitleEnvironmentCamera.Shot{label="사거리의 아침",fromPosition=new Vector3(21,7,-52),toPosition=new Vector3(24,7.4f,-50),fromTarget=new Vector3(65,4,-23),toTarget=new Vector3(68,4,-22),fieldOfView=62},
                new TitleEnvironmentCamera.Shot{label="느긋한 골목길",fromPosition=new Vector3(-44,6.5f,8),toPosition=new Vector3(-44,6.8f,12),fromTarget=new Vector3(-44,3.6f,48),toTarget=new Vector3(-43,3.6f,52),fieldOfView=62},
                new TitleEnvironmentCamera.Shot{label="상가 앞을 지나서",fromPosition=new Vector3(0,6,-101),toPosition=new Vector3(-3,6.2f,-102),fromTarget=new Vector3(-38,3.5f,-103),toTarget=new Vector3(-41,3.5f,-103),fieldOfView=62},
                new TitleEnvironmentCamera.Shot{label="골목 위의 풍경",fromPosition=new Vector3(74,16,12),toPosition=new Vector3(77,16.4f,15),fromTarget=new Vector3(100,6,50),toTarget=new Vector3(103,6,53),fieldOfView=58}
            };
            var list=data.FindProperty("shots");list.arraySize=shots.Length;
            for(int i=0;i<shots.Length;i++){var element=list.GetArrayElementAtIndex(i);var s=shots[i];element.FindPropertyRelative("label").stringValue=s.label;element.FindPropertyRelative("fromPosition").vector3Value=s.fromPosition;element.FindPropertyRelative("toPosition").vector3Value=s.toPosition;element.FindPropertyRelative("fromTarget").vector3Value=s.fromTarget;element.FindPropertyRelative("toTarget").vector3Value=s.toTarget;element.FindPropertyRelative("fieldOfView").floatValue=s.fieldOfView;}
            data.ApplyModifiedPropertiesWithoutUndo();main.transform.position=shots[0].fromPosition;main.transform.LookAt(shots[0].fromTarget);main.fieldOfView=62;
            return controller;
        }

        private static void EnsureFolder(string path){string current="Assets";foreach(string part in path.Split('/').Skip(1)){string next=current+"/"+part;if(!AssetDatabase.IsValidFolder(next))AssetDatabase.CreateFolder(current,part);current=next;}}
    }
}
