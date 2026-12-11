using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DeliveryRider.Editor
{
    public sealed class GameAudioTunerWindow : EditorWindow
    {
        [SerializeField] private GameAudioSettings settings;
        [SerializeField] private bool music, repeatSfx, useGameVolume = true;
        [SerializeField] private int selected = -1;
        [SerializeField] private string search = "";
        private readonly List<int> rows = new List<int>();
        private SerializedObject serialized;
        private GameAudioPreview preview;
        private ListView list;
        private ScrollView details;
        private Label status;
        private HelpBox error;
        private bool saveQueued;
        private double saveAt, statusAt;

        [MenuItem("Tools/Delivery Rider/Audio/Audio Tuner")]
        public static void Open()
        {
            var window = GetWindow<GameAudioTunerWindow>();
            window.titleContent = new GUIContent("오디오 조정기");
            window.minSize = new Vector2(800, 500);
            window.Show();
        }

        private void OnEnable()
        {
            if (settings == null) settings = AssetDatabase.LoadAssetAtPath<GameAudioSettings>(AudioManagerSetup.SettingsPath);
            preview = new GameAudioPreview();
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += FlushSave;
            Undo.undoRedoPerformed += OnUndo;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= FlushSave;
            Undo.undoRedoPerformed -= OnUndo;
            FlushSave();
            preview?.Dispose();
            serialized?.Dispose();
        }

        public void CreateGUI()
        {
            rootVisualElement.Clear();
            var styles = AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/_Game/Editor/GameAudioTunerWindow.uss");
            if (styles != null) rootVisualElement.styleSheets.Add(styles);
            rootVisualElement.AddToClassList("audio-tuner");
            var bar = new Toolbar();
            var asset = new ObjectField("설정 자산") { objectType = typeof(GameAudioSettings), allowSceneObjects = false, value = settings, name = "audioSettings" };
            asset.AddToClassList("asset-picker");
            asset.RegisterValueChangedCallback(e =>
            {
                FlushSave(); preview.StopAll(); settings = e.newValue as GameAudioSettings; selected = 0; BindSettings();
            });
            bar.Add(asset);
            bar.Add(new ToolbarButton(SaveNow) { text = "지금 저장", tooltip = "변경값은 잠시 후 자동 저장됩니다." });
            bar.Add(new ToolbarButton(() => { if (settings != null) EditorGUIUtility.PingObject(settings); }) { text = "자산 보기" });
            rootVisualElement.Add(bar);

            var filters = new Toolbar();
            var kind = new ToolbarMenu { text = music ? "BGM" : "효과음", name = "soundCategory" };
            foreach (bool isMusic in new[] { false, true })
                kind.menu.AppendAction(isMusic ? "BGM" : "효과음", _ => { music = isMusic; kind.text = music ? "BGM" : "효과음"; selected = 0; RefreshRows(); });
            filters.Add(kind);
            var find = new ToolbarSearchField { value = search, name = "soundSearch" };
            find.AddToClassList("search");
            find.RegisterValueChangedCallback(e => { search = e.newValue; RefreshRows(); });
            filters.Add(find);
            rootVisualElement.Add(filters);

            var body = new VisualElement(); body.AddToClassList("body"); rootVisualElement.Add(body);
            list = new ListView { name = "soundList", fixedItemHeight = 46, selectionType = SelectionType.Single, itemsSource = rows };
            list.AddToClassList("sound-list");
            list.makeItem = () =>
            {
                var row = new VisualElement(); row.AddToClassList("sound-row");
                row.Add(new Label { name = "soundId" });
                var clip = new Label { name = "clipName" }; clip.AddToClassList("muted"); row.Add(clip);
                return row;
            };
            list.bindItem = (element, index) =>
            {
                var sound = Sounds[rows[index]];
                element.Q<Label>("soundId").text = string.IsNullOrEmpty(sound.Id) ? "(ID 없음)" : sound.Id;
                element.Q<Label>("clipName").text = (sound.Clip != null ? sound.Clip.name : "음원 미지정") + " · " + sound.Volume.ToString("0.###");
            };
            list.selectionChanged += values =>
            {
                if (values.FirstOrDefault() is int index) { selected = index; BuildDetails(); }
            };
            list.itemsChosen += _ => PlaySelected();
            body.Add(list);
            details = new ScrollView { name = "soundDetails" }; details.AddToClassList("details"); body.Add(details);
            error = new HelpBox("", HelpBoxMessageType.Error); error.style.display = DisplayStyle.None; rootVisualElement.Add(error);
            status = new Label { name = "audioStatus" }; status.AddToClassList("status"); rootVisualElement.Add(status);
            BindSettings();
        }

        private GameAudioSettings.Sound[] Sounds => settings == null ? Array.Empty<GameAudioSettings.Sound>() : music ? settings.Bgm : settings.Sfx;

        private void BindSettings()
        {
            serialized?.Dispose();
            serialized = settings != null ? new SerializedObject(settings) : null;
            RefreshRows();
        }

        private void RefreshRows()
        {
            if (list == null) return;
            rows.Clear();
            var sounds = Sounds;
            for (int i = 0; i < sounds.Length; i++)
            {
                var sound = sounds[i];
                if (string.IsNullOrWhiteSpace(search) || (sound.Id ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0
                    || sound.Clip != null && sound.Clip.name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0) rows.Add(i);
            }
            list.Rebuild();
            int row = rows.IndexOf(selected);
            if (row < 0 && rows.Count > 0)
            {
                row = rows.FindIndex(index => sounds[index].Clip != null);
                if (row < 0) row = 0;
                selected = rows[row];
            }
            list.SetSelectionWithoutNotify(row >= 0 ? new[] { row } : Array.Empty<int>());
            BuildDetails();
        }

        private void BuildDetails()
        {
            details.Clear();
            if (settings == null) { details.Add(new HelpBox("GameAudioSettings 자산을 선택하세요.", HelpBoxMessageType.Info)); return; }
            if (!rows.Contains(selected)) { details.Add(new Label("검색 결과가 없습니다.")); return; }
            var sound = Sounds[selected];
            var heading = new Label(sound.Id); heading.AddToClassList("heading"); details.Add(heading);
            details.Add(new Label(music ? "배경 음악" : "효과음"));
            var clip = new ObjectField("음원") { objectType = typeof(AudioClip), allowSceneObjects = false, value = sound.Clip };
            clip.RegisterValueChangedCallback(e =>
            {
                Edit("clip", p => p.objectReferenceValue = e.newValue);
                details.Q<Button>("playSelected")?.SetEnabled(e.newValue != null);
            }); details.Add(clip);
            var volume = new Slider("개별 볼륨", 0, 1) { value = sound.Volume, showInputField = true, name = "volumeSlider" };
            volume.RegisterValueChangedCallback(e => Edit("volume", p => p.floatValue = Mathf.Clamp01(e.newValue))); details.Add(volume);
            var pitch = new Slider("피치", .1f, 3) { value = sound.Pitch, showInputField = true };
            pitch.RegisterValueChangedCallback(e => Edit("pitch", p => p.floatValue = Mathf.Clamp(e.newValue, .1f, 3))); details.Add(pitch);

            var controls = new VisualElement(); controls.AddToClassList("controls");
            var play = new Button(PlaySelected) { text = music ? "BGM 반복 재생" : "효과음 재생", name = "playSelected" };
            play.SetEnabled(sound.Clip != null); controls.Add(play);
            controls.Add(new Button(() => preview.StopVoice(music)) { text = "선택 채널 정지" }); details.Add(controls);
            if (!music)
            {
                var repeat = new Toggle("효과음 반복 듣기") { value = repeatSfx };
                repeat.RegisterValueChangedCallback(e => { repeatSfx = e.newValue; RefreshPreview(); }); details.Add(repeat);
                var advanced = new Foldout { text = "3D · 재생 설정", value = false };
                AddFloat(advanced, "최소 거리", "minDistance", sound.MinDistance, .01f);
                AddFloat(advanced, "최대 거리", "maxDistance", sound.MaxDistance, sound.MinDistance);
                AddFloat(advanced, "최소 재생 간격", "minimumInterval", sound.MinimumInterval, 0);
                var persist = new Toggle("씬 전환 중 재생 유지") { value = sound.PersistAcrossScenes };
                persist.RegisterValueChangedCallback(e => Edit("persistAcrossScenes", p => p.boolValue = e.newValue)); advanced.Add(persist); details.Add(advanced);
            }
            var applyGame = new Toggle("현재 게임 사용자 음량으로 미리 듣기") { value = useGameVolume };
            applyGame.RegisterValueChangedCallback(e => { useGameVolume = e.newValue; RefreshPreview(); }); details.Add(applyGame);
            var stop = new VisualElement(); stop.AddToClassList("controls");
            stop.Add(new Button(() => preview.StopVoice(true)) { text = "BGM 정지" });
            stop.Add(new Button(() => preview.StopVoice(false)) { text = "효과음 정지" });
            stop.Add(new Button(preview.StopAll) { text = "미리 듣기 모두 정지" }); details.Add(stop);
            details.Add(new HelpBox("BGM을 재생한 채 효과음을 골라 비교할 수 있습니다. 볼륨·피치는 재생 중 바로 반영됩니다. 변경값은 설정 자산에 자동 저장되며 Ctrl+Z로 되돌릴 수 있습니다.", HelpBoxMessageType.Info));
            details.Add(new HelpBox("미리 듣기는 2D 기준입니다. 거리 감쇠와 실제 사건 타이밍은 게임에서 확인하세요. Play 모드에서는 같은 설정 자산을 쓰는 게임에도 변경값이 바로 반영됩니다.", HelpBoxMessageType.Info));
        }

        private void AddFloat(VisualElement parent, string caption, string property, float value, float minimum)
        {
            var field = new FloatField(caption) { value = value, isDelayed = true };
            field.RegisterValueChangedCallback(e =>
            {
                float clamped = Mathf.Max(minimum, e.newValue); field.SetValueWithoutNotify(clamped);
                Edit(property, p => p.floatValue = clamped);
                if (property == "minDistance" || property == "maxDistance") BuildDetails();
            });
            parent.Add(field);
        }

        private void Edit(string field, Action<SerializedProperty> write)
        {
            if (serialized == null || selected >= Sounds.Length) return;
            serialized.Update();
            var entry = serialized.FindProperty(music ? "bgm" : "sfx").GetArrayElementAtIndex(selected);
            write(entry.FindPropertyRelative(field));
            if (field == "minDistance" || field == "maxDistance")
            {
                var minimum = entry.FindPropertyRelative("minDistance");
                var maximum = entry.FindPropertyRelative("maxDistance");
                maximum.floatValue = Mathf.Max(minimum.floatValue, maximum.floatValue);
            }
            if (!serialized.ApplyModifiedProperties()) return;
            Changed();
        }

        private void Changed()
        {
            saveQueued = true; saveAt = EditorApplication.timeSinceStartup + .4;
            list?.RefreshItems();
            var manager = AudioManager.Instance;
            if (Application.isPlaying && manager != null && manager.Settings == settings) manager.RefreshSettings();
            RefreshPreview();
        }

        private void OnUndo()
        {
            if (serialized == null) return;
            serialized.Update(); RefreshRows(); Changed();
        }

        private GameAudioSettings.Sound Find(bool bgm, string id)
        {
            if (settings == null || string.IsNullOrEmpty(id)) return null;
            return (bgm ? settings.Bgm : settings.Sfx).FirstOrDefault(sound => sound.Id == id);
        }

        private float PreviewGain(bool bgm)
        {
            if (!useGameVolume) return bgm ? settings.BgmVolume : settings.SfxVolume;
            GameSettings.GetAudioVolumes(out float bgmGain, out float sfxGain, out float master);
            return (bgm ? bgmGain : sfxGain) * master;
        }

        private void PlaySelected()
        {
            if (settings == null || !rows.Contains(selected)) return;
            TryPreview(() => preview.SetVoice(music, Sounds[selected], PreviewGain(music), music || repeatSfx, true));
        }

        private void RefreshPreview()
        {
            TryPreview(() =>
            {
                var bgm = Find(true, preview.BgmId); var sfx = Find(false, preview.SfxId);
                if (bgm != null) preview.SetVoice(true, bgm, PreviewGain(true), true, false);
                else preview.StopVoice(true);
                if (sfx != null) preview.SetVoice(false, sfx, PreviewGain(false), repeatSfx, false);
                else preview.StopVoice(false);
            });
        }

        private void TryPreview(Action action)
        {
            try { action(); error.style.display = DisplayStyle.None; }
            catch (Exception exception) { ShowPreviewError(exception); }
        }

        private void ShowPreviewError(Exception exception)
        {
            preview.StopAll();
            if (error == null) { Debug.LogException(exception); return; }
            error.text = exception.GetBaseException().Message; error.style.display = DisplayStyle.Flex;
        }

        private void Tick()
        {
            try { preview?.Tick(); }
            catch (Exception exception) { ShowPreviewError(exception); }
            double now = EditorApplication.timeSinceStartup;
            if (saveQueued && now >= saveAt && !EditorApplication.isCompiling && !EditorApplication.isUpdating) FlushSave();
            if (status != null && now >= statusAt)
            {
                statusAt = now + .15;
                status.text = "BGM: " + (preview.BgmId ?? "정지") + "  /  효과음: " + (preview.SfxId ?? "정지")
                    + ((preview.BgmId != null || preview.SfxId != null) ? "  ·  " + preview.PlaybackSeconds.ToString("0.0") + "초" : "")
                    + (saveQueued ? "  ·  저장 대기" : settings != null && EditorUtility.IsDirty(settings) ? "  ·  저장 필요" : "  ·  저장됨");
            }
        }

        private void FlushSave()
        {
            if (saveQueued) SaveNow();
        }

        private void SaveNow()
        {
            if (settings == null) return;
            AssetDatabase.SaveAssetIfDirty(settings); saveQueued = false;
        }

        private void OnPlayModeChanged(PlayModeStateChange state)
        {
            preview.StopAll(); FlushSave();
            if (state == PlayModeStateChange.EnteredPlayMode || state == PlayModeStateChange.EnteredEditMode) BindSettings();
        }
    }
}
