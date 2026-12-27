using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDK3.Persistence;
using VRC.SDK3.Rendering;
using VRC.SDKBase;

namespace WalkIn
{
    /// <summary>
    /// Runs one or more converted shaders in a world: the same time for everybody, fading from one to the next, shared settings, and quality per visitor.
    /// Other scripts can call Show, SetValue, UsePreset, SetSpeed and SetQuality.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class WalkInPlace : UdonSharpBehaviour
    {
        [Header("Shaders, one after the other")]
        public MeshRenderer[] places = new MeshRenderer[0];
        [Tooltip("The material that draws a place at a lower resolution, for every place.")] public Material[] pictureMaterials = new Material[0];
        [Tooltip("Name, author and licence of every place, shown on the panel.")] public string[] credits = new string[0];
        [Tooltip("How long it takes to fade to another shader, in seconds.")] public float fadeSeconds = 4;
        [Tooltip("Go to the next shader by itself after this many seconds. 0 is never.")] public float nextAfter;

        [Header("Shared by everybody")]
        [Tooltip("When on, only the owner of the instance can change what everybody sees.")] public bool onlyInstanceOwner;
        public float speed = 1;

        [Header("Quality on PC")]
        [Range(0.25f, 1.5f)] public float resolution = 1; public int maxSteps; public int targetFps = 90;
        [Header("Quality on Quest and phones")]
        [Range(0.25f, 1.5f)] public float questResolution = 0.6f; public int questMaxSteps = 64; public int questTargetFps = 60;
        [Tooltip("Lowers the resolution, and after that the steps, until the frame rate is reached.")] public bool automatic = true;
        [Tooltip("Room around the view of an eye in the picture of a lower resolution. What falls outside is drawn directly.")] public float pictureMargin = 1.15f;
        public RenderTexture picture0, picture1;
        [Tooltip("The same for Quest and phones, where a large picture costs time even when only a part of it is used.")] public RenderTexture questPicture0, questPicture1;

        // the buffers of shaders with several passes, written by the editor. Reads are places in the list of buffers, four for every buffer and every place, or -1.
        [HideInInspector] public int[] bufferPlaces = new int[0]; [HideInInspector] public Material[] bufferMaterials = new Material[0]; [HideInInspector] public int[] bufferReads = new int[0]; [HideInInspector] public int[] placeReads = new int[0];
        [HideInInspector] public RenderTexture[] bufferFront = new RenderTexture[0]; [HideInInspector] public RenderTexture[] bufferBack = new RenderTexture[0];

        // the settings of the shaders, written by the editor: one row is one number
        [HideInInspector] public string[] rowNames = new string[0]; [HideInInspector] public string[] rowProperties = new string[0]; [HideInInspector] public int[] rowPlaces = new int[0];
        [HideInInspector] public int[] rowParts = new int[0]; [HideInInspector] public float[] rowMin = new float[0]; [HideInInspector] public float[] rowMax = new float[0]; [HideInInspector] public float[] rowStart = new float[0];
        [HideInInspector] public int[] rowKinds = new int[0]; // 0 number, 1 whole number, 2 switch
        [HideInInspector] public int rowsKey; // differs when the rows are not the same, such as after an upload for only one platform
        [HideInInspector] public float[] presets = new float[0]; // one after the other, each as long as there are rows

        [HideInInspector] public Text title, credit, pageText, status; [HideInInspector] public GameObject nextShader, nextLook; [HideInInspector] public Slider[] sliders = new Slider[0]; [HideInInspector] public Text[] labels = new Text[0];

        // what everybody sees
        [UdonSynced] private double timeFrom; [UdonSynced] private float timeAt; [UdonSynced] private float syncedSpeed = 1; [UdonSynced] private int shown; [UdonSynced] private double shownSince; [UdonSynced] private float[] values = new float[0]; [UdonSynced] private int valuesKey;
        // what only this visitor sees
        private float myResolution = 1; private int mySteps; private int myTarget; private bool myAutomatic;

        private Material[] materials; private int visible = -1, fadingOut = -1; private float fade = 1; private bool ready, restored, filling; private int page; private float[] applied, ownSpeed, ownStart, filled = new float[0];
        private int[] steps; private float untilStep;
        private VRCPlayerApi me;

        // ---- automatic quality ----
        private int level, failed = -1, futile, before; private float window, longest, slow, wait = 6, good, retryAt, patience = 60, windowFrames; private const int Levels = 8;

        void Start()
        {
            me = Networking.LocalPlayer;
            materials = new Material[places.Length];
            ownSpeed = new float[places.Length];
            steps = new int[places.Length];
            ownStart = new float[places.Length];
            for (int i = 0; i < places.Length; i++)
            {
                materials[i] = places[i].material;
                materials[i].SetFloat("_TimeSynced", 1);
                ownSpeed[i] = materials[i].GetFloat("_TimeSpeed");
                ownStart[i] = materials[i].GetFloat("_TimeOffset");
                if (i < pictureMaterials.Length && pictureMaterials[i] != null)
                {
                    pictureMaterials[i].CopyPropertiesFromMaterial(materials[i]);
                }
                places[i].enabled = false;
            }
#if UNITY_ANDROID || UNITY_IOS
            if (questPicture0 != null && questPicture1 != null)
            {
                picture0 = questPicture0;
                picture1 = questPicture1;
            }
#endif
            Defaults();
            applied = new float[rowStart.Length];
            for (int i = 0; i < applied.Length; i++)
                applied[i] = rowStart[i];
            // the materials of the buffers are files of the project and can be left with other values
            for (int i = 0; i < rowPlaces.Length; i++)
                for (int b = 0; b < bufferMaterials.Length; b++)
                {
                    if (bufferPlaces[b] != rowPlaces[i])
                        continue;
                    Material from = materials[rowPlaces[i]];
                    if (rowParts[i] < 0)
                        bufferMaterials[b].SetFloat(rowProperties[i], from.GetFloat(rowProperties[i]));
                    else if (rowKinds[i] == 3)
                        bufferMaterials[b].SetColor(rowProperties[i], from.GetColor(rowProperties[i]));
                    else
                        bufferMaterials[b].SetVector(rowProperties[i], from.GetVector(rowProperties[i]));
                }
            ready = true;
            if (nextShader != null)
                nextShader.SetActive(places.Length > 1);
            if (nextLook != null)
                nextLook.SetActive(rowStart.Length > 0 && presets.Length >= rowStart.Length);
            if (Networking.IsOwner(gameObject) && timeFrom == 0)
                Begin();
            Follow();
            ApplyQuality();
            ShowPage();
        }

        private void Defaults()
        {
#if UNITY_ANDROID || UNITY_IOS
            myResolution = questResolution;
            mySteps = questMaxSteps;
            myTarget = questTargetFps;
#else
            myResolution = resolution;
            mySteps = maxSteps;
            myTarget = targetFps;
#endif
            myAutomatic = automatic;
            level = 0;
            failed = -1;
        }
        /// <summary>The first one in the instance starts the clock. Until then, or until the data of the owner has arrived, timeFrom is 0.</summary>
        private void Begin()
        {
            syncedSpeed = speed;
            timeFrom = Networking.GetServerTimeInSeconds();
            timeAt = 0;
            shownSince = timeFrom;
            values = Copy(rowStart);
            valuesKey = rowsKey;
            RequestSerialization();
        }
        public override void OnOwnershipTransferred(VRCPlayerApi player)
        {
            // the owner left before anything arrived here
            if (ready && timeFrom == 0 && Utilities.IsValid(player) && player.isLocal)
                Begin();
        }

        private float[] Copy(float[] from)
        {
            float[] to = new float[from.Length];
            for (int i = 0; i < to.Length; i++)
                to[i] = from[i];
            return to;
        }
        private void Send()
        {
            RequestSerialization();
        }
        /// <summary>Seconds since a moment on the clock of the server, which starts again after some weeks.</summary>
        private float Since(double moment)
        {
            return (float)Networking.CalculateServerDeltaTime(Networking.GetServerTimeInSeconds(), moment);
        }
        public override void OnDeserialization()
        {
            if (ready)
            {
                Follow();
                ShowPage();
            }
        }

        // ---- for other scripts ----
        /// <summary>Fades to another shader, for everybody.</summary>
        public void Show(int place)
        {
            if (place < 0 || place >= places.Length || place == shown || !Take())
                return;
            shown = place;
            shownSince = Networking.GetServerTimeInSeconds();
            Send();
            Follow();
            ShowPage();
        }
        /// <summary>Changes a setting for everybody, by the name of its material property. part: 0 to 3 for x, y, z and w of a colour or vector.</summary>
        public void SetValue(int place, string property, int part, float value)
        {
            for (int i = 0; i < rowProperties.Length; i++)
                if (rowPlaces[i] == place && rowProperties[i] == property && Mathf.Max(0, rowParts[i]) == part)
                    SetRow(i, value);
            ShowPage();
        }
        /// <summary>Changes all settings to a saved look, for everybody.</summary>
        public void UsePreset(int preset)
        {
            int n = rowStart.Length;
            if (n == 0 || preset < 0 || (preset + 1) * n > presets.Length || !Take() || !SameRows())
                return;
            for (int i = 0; i < n; i++)
                values[i] = presets[preset * n + i];
            Send();
            Follow();
            ShowPage();
        }
        /// <summary>Changes how fast time passes, for everybody. 0 stands still.</summary>
        public void SetSpeed(float to)
        {
            if (!Take())
                return;
            double now = Networking.GetServerTimeInSeconds();
            timeAt = Now();
            timeFrom = now;
            syncedSpeed = to;
            Send();
            ShowPage();
        }
        /// <summary>Changes the quality for this visitor only. steps 0 leaves it to the shader.</summary>
        public void SetQuality(float newResolution, int steps, bool auto)
        {
            myResolution = Mathf.Clamp(newResolution, 0.25f, 1.5f);
            mySteps = Mathf.Max(0, steps);
            myAutomatic = auto;
            level = 0;
            failed = -1;
            ApplyQuality();
            Save();
            ShowPage();
        }
        public float CurrentResolution()
        {
            return myResolution * Lower(level);
        }
        public int CurrentLevel()
        {
            return level;
        }
        public float CurrentTime()
        {
            return Now();
        }

        private void SetRow(int i, float value)
        {
            if (!SameRows() || values[i] == value || !Take())
                return;
            values[i] = value;
            Send();
            Follow();
        }
        private bool Take()
        {
            if (!ready || !Utilities.IsValid(me))
                return false;
            if (onlyInstanceOwner && !me.isInstanceOwner)
                return false;
            if (timeFrom == 0)
            {
                if (!Networking.IsOwner(gameObject))
                    return false; // what everybody sees has not arrived yet
                Begin();
            }
            if (!Networking.IsOwner(gameObject))
                Networking.SetOwner(me, gameObject);
            return true;
        }
        /// <summary>Whether the shared values belong to the settings of this build. PC and Quest can be uploaded at different moments.</summary>
        private bool SameRows()
        {
            return valuesKey == rowsKey && values.Length == rowStart.Length;
        }
        private float Now()
        {
            return timeFrom == 0 ? 0 : timeAt + Since(timeFrom) * syncedSpeed;
        }

        /// <summary>Brings the materials in line with the synced values.</summary>
        private void Follow()
        {
            if (places.Length == 0)
                return;
            int now = Mathf.Clamp(shown, 0, places.Length - 1);
            if (SameRows())
                for (int i = 0; i < applied.Length; i++)
                    if (applied[i] != values[i])
                    {
                        applied[i] = values[i];
                        ApplyRow(i);
                    }
            if (visible == now)
                return;
            if (fadingOut >= 0 && fadingOut != now)
                places[fadingOut].enabled = false;
            fadingOut = visible;
            visible = now;
            fade = fadingOut < 0 || fadeSeconds <= 0 ? 1 : Mathf.Clamp01(Since(shownSince) / fadeSeconds);
            places[now].enabled = true;
            ApplyFade();
        }
        private void ApplyRow(int i)
        {
            if (rowPlaces[i] >= materials.Length)
                return;
            Material m = materials[rowPlaces[i]];
            int part = rowParts[i], place = rowPlaces[i];
            float x = rowKinds[i] == 1 ? Mathf.Round(applied[i]) : applied[i];
            if (part < 0)
            {
                m.SetFloat(rowProperties[i], x);
                if (HasPicture(rowPlaces[i]))
                    pictureMaterials[rowPlaces[i]].SetFloat(rowProperties[i], x);
                for (int b = 0; b < bufferMaterials.Length; b++)
                    if (bufferPlaces[b] == place)
                        bufferMaterials[b].SetFloat(rowProperties[i], x);
                return;
            }
            if (rowKinds[i] == 3)
            {
                Color c = m.GetColor(rowProperties[i]);
                c[part] = x;
                m.SetColor(rowProperties[i], c);
                if (HasPicture(rowPlaces[i]))
                    pictureMaterials[rowPlaces[i]].SetColor(rowProperties[i], c);
                for (int b = 0; b < bufferMaterials.Length; b++)
                    if (bufferPlaces[b] == place)
                        bufferMaterials[b].SetColor(rowProperties[i], c);
                return;
            }
            Vector4 v = m.GetVector(rowProperties[i]);
            v[part] = x;
            m.SetVector(rowProperties[i], v);
            if (HasPicture(rowPlaces[i]))
                pictureMaterials[rowPlaces[i]].SetVector(rowProperties[i], v);
            for (int b = 0; b < bufferMaterials.Length; b++)
                if (bufferPlaces[b] == place)
                    bufferMaterials[b].SetVector(rowProperties[i], v);
        }
        private bool HasPicture(int i)
        {
            return i >= 0 && i < pictureMaterials.Length && pictureMaterials[i] != null && picture0 != null && picture1 != null;
        }
        private void ApplyFade()
        {
            if (fade >= 1)
            {
                if (fadingOut >= 0)
                {
                    places[fadingOut].enabled = false;
                    fadingOut = -1;
                }
                materials[visible].SetFloat("_Fade", 1);
                return;
            }
            materials[visible].SetFloat("_Fade", fade);
            materials[visible].SetFloat("_FadeFlip", 1);
            materials[fadingOut].SetFloat("_Fade", 1 - fade);
            materials[fadingOut].SetFloat("_FadeFlip", 0);
        }

        void Update()
        {
            if (!ready || visible < 0)
                return;
            float time = Now();
            materials[visible].SetFloat("_TimeOffset", ownStart[visible] + time * ownSpeed[visible]);
            if (fadingOut >= 0)
                materials[fadingOut].SetFloat("_TimeOffset", ownStart[fadingOut] + time * ownSpeed[fadingOut]);
            if (fadingOut >= 0 || fade < 1)
            {
                fade = Mathf.Clamp01(Since(shownSince) / Mathf.Max(0.01f, fadeSeconds));
                ApplyFade();
            }
            if (nextAfter > 0 && places.Length > 1 && timeFrom != 0 && Networking.IsOwner(gameObject) && Since(shownSince) > nextAfter)
            {
                shown = (shown + 1) % places.Length;
                shownSince = Networking.GetServerTimeInSeconds();
                Send();
                Follow();
                ShowPage();
            }
            // the buffers go on at 60 steps a second at most, whatever the frame rate is, and stand still with the time
            untilStep -= Time.deltaTime;
            if (steps[visible] < 2 || untilStep <= 0 && syncedSpeed != 0)
            {
                untilStep = Mathf.Max(untilStep + 1f / 60, 0);
                StepBuffers(visible);
            }
            if (myAutomatic)
                Measure(Time.unscaledDeltaTime);
        }

        /// <summary>Draws the buffers of a place once. A buffer that reads itself or a later one sees the picture of the step before.</summary>
        private void StepBuffers(int place)
        {
            bool any = false;
            for (int b = 0; b < bufferMaterials.Length; b++)
            {
                if (bufferPlaces[b] != place)
                    continue;
                if (!any)
                    steps[place]++;
                any = true;
                Material m = bufferMaterials[b];
                if (steps[place] == 1)
                {
                    // nothing of the last visit, or of the editor
                    m.SetFloat("_TimeSynced", 1);
                    VRCGraphics.Blit(Texture2D.blackTexture, bufferFront[b]);
                }
            }
            if (!any)
                return;
            for (int b = 0; b < bufferMaterials.Length; b++)
            {
                if (bufferPlaces[b] != place)
                    continue;
                Material m = bufferMaterials[b];
                m.SetFloat("_TimeOffset", materials[place].GetFloat("_TimeOffset"));
                Bind(m, place, bufferReads, b);
                VRCGraphics.Blit(null, bufferBack[b], m);
                RenderTexture drawn = bufferBack[b];
                bufferBack[b] = bufferFront[b];
                bufferFront[b] = drawn;
            }
            Bind(materials[place], place, placeReads, place);
            if (HasPicture(place))
                Bind(pictureMaterials[place], place, placeReads, place);
        }
        private void Bind(Material m, int place, int[] reads, int at)
        {
            m.SetFloat("_Step", steps[place]);
            for (int c = 0; c < 4; c++)
            {
                int b = reads[at * 4 + c];
                if (b >= 0)
                    m.SetTexture("iChannel" + c, bufferFront[b]);
            }
        }

        // ---- quality ----
        private float Lower(int l)
        {
            return l == 0 ? 1 : l == 1 ? 0.85f : l == 2 ? 0.72f : l == 3 ? 0.61f : l == 4 ? 0.52f : 0.44f;
        }
        private float Fewer(int l)
        {
            return l < 6 ? 1 : l == 6 ? 0.7f : 0.5f;
        }

        /// <summary>
        /// Once a second: too slow goes down a level at once, fast enough goes up a level after a while. A level that was too slow is not tried again soon.
        /// Frame times stop at the refresh rate, so there is no way to see how much time is left. When going down does not help, something else is slow and the level goes back.
        /// </summary>
        public void Measure(float seconds)
        {
            if (seconds > 0.5f)
            {
                wait = Mathf.Max(wait, 2);
                return;
            } // loading, or the headset was off
            if (wait > 0)
            {
                wait -= seconds;
                window = 0;
                windowFrames = 0;
                longest = 0;
                return;
            }
            window += seconds;
            windowFrames++;
            if (seconds > longest)
                longest = seconds;
            retryAt -= seconds;
            if (window < 1)
                return;
            float average = windowFrames > 3 ? (window - longest) / (windowFrames - 1) : window / windowFrames, want = 1f / Mathf.Max(10, myTarget);
            window = 0;
            windowFrames = 0;
            longest = 0;
            if (average > want * 1.08f)
            {
                good = 0;
                if (retryAt > 0 && futile >= 3)
                    return; // it was not the shader
                futile = level > 0 && slow > 0 && average > slow * 0.95f ? futile + 1 : 0;
                if (futile == 0 && slow == 0)
                    before = level;
                if (futile >= 3)
                {
                    retryAt = 120;
                    slow = 0;
                    SetLevel(before);
                    return;
                }
                slow = average;
                failed = level;
                if (level < Levels - 1)
                {
                    int to = level + (average > want * 1.6f && level < Levels - 2 ? 2 : 1);
                    while (to < 6 && Detail(to) > Detail(level) * 0.95f)
                        to++; // the size of the picture is limited, so on a large screen some levels look the same
                    SetLevel(to);
                }
                return;
            }
            slow = 0;
            futile = 0;
            good += 1;
            if (level == 0 || good < 10)
                return;
            if (level - 1 <= failed && retryAt > 0)
                return;
            if (level - 1 <= failed)
            {
                retryAt = patience;
                patience = Mathf.Min(patience * 2, 960);
            }
            good = 0;
            SetLevel(level - 1);
        }
        private void SetLevel(int to)
        {
            level = Mathf.Clamp(to, 0, Levels - 1);
            wait = 1;
            ApplyQuality();
            if (status != null)
                ShowStatus();
        }

        private void ApplyQuality()
        {
            int steps = mySteps;
            if (Fewer(level) < 1)
                steps = Mathf.Max(16, (int)((mySteps > 0 ? mySteps : 100) * Fewer(level)));
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i].SetFloat("_MaxSteps", steps);
                if (HasPicture(i))
                    pictureMaterials[i].SetFloat("_MaxSteps", steps);
            }
        }

        /// <summary>How many pixels high and wide the view is at a level, as if it was square.</summary>
        private float Detail(int l)
        {
            VRCCameraSettings view = VRCCameraSettings.ScreenCamera;
            float share = myResolution * Lower(l);
            if (!HasPicture(visible))
                return 1; // a window or a model has no resolution of its own
            if (!Utilities.IsValid(view))
                return share;
            float screen = Mathf.Sqrt((float)view.PixelWidth * view.PixelHeight), margin = view.StereoEnabled ? pictureMargin : 1.01f;
            return Mathf.Abs(share - 1) < 0.01f ? screen : Mathf.Min(screen * share, picture0.width / margin);
        }

        /// <summary>Draws the view of each eye into a picture first when the resolution is not the one of the screen.</summary>
        public override void PostLateUpdate()
        {
            if (!ready || visible < 0)
                return;
            float share = CurrentResolution();
            VRCCameraSettings view = VRCCameraSettings.ScreenCamera;
            // more than the screen has only helps when the picture is large enough for it
            bool direct = Mathf.Abs(share - 1) < 0.01f || share > 1 && Utilities.IsValid(view) && Detail(level) <= Mathf.Sqrt((float)view.PixelWidth * view.PixelHeight);
            if (!direct)
                DrawPictures(visible, share);
            materials[visible].SetFloat("_Picture", direct || !HasPicture(visible) ? 0 : lastShare);
            // during a fade the other shader is drawn directly: two sets of pictures would cost more than they save
            if (fadingOut >= 0)
                materials[fadingOut].SetFloat("_Picture", 0);
        }
        private float lastShare;
        private void DrawPictures(int i, float share)
        {
            if (!HasPicture(i))
                return;
            VRCCameraSettings view = VRCCameraSettings.ScreenCamera;
            if (!Utilities.IsValid(view))
                return;
            bool two = view.StereoEnabled;
            Transform place = places[i].transform;
            float up = Mathf.Tan(Mathf.Clamp(view.FieldOfView, 10, 150) * 0.5f * Mathf.Deg2Rad), margin = two ? pictureMargin : 1.01f;
            Vector4 tan = new Vector4(up * Mathf.Max(0.3f, view.Aspect) * margin, up * margin, 0, 0);
            lastShare = Mathf.Clamp(Mathf.Sqrt((float)view.PixelWidth * view.PixelHeight / ((float)picture0.width * picture0.height)) * share * margin, 0.05f, 1);
            Material m = materials[i], p = pictureMaterials[i];
            m.SetVector("_PictureTan", tan);
            p.SetVector("_PictureTan", tan);
            p.SetVector("_PictureSize", new Vector4(picture0.width, picture0.height, 0, 0));
            p.SetFloat("_Picture", lastShare);
            p.SetFloat("_TimeOffset", m.GetFloat("_TimeOffset"));
            DrawPicture(place, m, p, two ? VRCCameraSettings.GetEyePosition(Camera.StereoscopicEye.Left) : view.Position, two ? VRCCameraSettings.GetEyeRotation(Camera.StereoscopicEye.Left) : view.Rotation, picture0, "_Picture0", "_Picture0Turn");
            if (two)
                DrawPicture(place, m, p, VRCCameraSettings.GetEyePosition(Camera.StereoscopicEye.Right), VRCCameraSettings.GetEyeRotation(Camera.StereoscopicEye.Right), picture1, "_Picture1", "_Picture1Turn");
        }
        private void DrawPicture(Transform place, Material m, Material p, Vector3 eye, Quaternion turn, RenderTexture to, string texture, string matrix)
        {
            Matrix4x4 t = Matrix4x4.Rotate(Quaternion.Inverse(turn) * place.rotation);
            p.SetVector("_PictureEye", place.InverseTransformPoint(eye));
            p.SetMatrix("_PictureTurn", t);
            m.SetTexture(texture, to);
            m.SetMatrix(matrix, t);
            VRCGraphics.Blit(null, to, p);
        }

        // ---- remembered per visitor ----
        public override void OnPlayerRestored(VRCPlayerApi player)
        {
            if (!Utilities.IsValid(player) || !player.isLocal)
                return;
            restored = true;
            float r;
            int s, f;
            bool a;
            if (PlayerData.TryGetFloat(player, Key("resolution"), out r) && r >= 0.25f && r <= 1.5f)
                myResolution = r;
            if (PlayerData.TryGetInt(player, Key("steps"), out s) && s >= 0)
                mySteps = s;
            if (PlayerData.TryGetInt(player, Key("fps"), out f) && f >= 10)
                myTarget = f;
            if (PlayerData.TryGetBool(player, Key("automatic"), out a))
                myAutomatic = a;
            if (ready)
            {
                ApplyQuality();
                ShowPage();
            }
        }
        // a PC and a Quest of the same person each keep their own
        private string Key(string name)
        {
#if UNITY_ANDROID || UNITY_IOS
            return "walk-in.quest." + name;
#else
            return "walk-in.pc." + name;
#endif
        }
        private void Save()
        {
            if (!restored)
                return;
            PlayerData.SetFloat(Key("resolution"), myResolution);
            PlayerData.SetInt(Key("steps"), mySteps);
            PlayerData.SetInt(Key("fps"), myTarget);
            PlayerData.SetBool(Key("automatic"), myAutomatic);
        }

        // ---- the panel: page 0 is the quality, the others are the settings of the shader that is shown ----
        private int[] pageRows = new int[0];
        public void _Moved()
        {
            if (filling || !ready)
                return;
            // only what the visitor moved: a slider can also differ because the value is outside its range
            if (page == 0)
            {
                myAutomatic = sliders[0].value > 0.5f;
                myTarget = (int)sliders[1].value;
                myResolution = sliders[2].value;
                mySteps = (int)sliders[3].value;
                level = 0;
                failed = -1;
                wait = 2;
                ApplyQuality();
                Save();
                if (Touched(4))
                    SetSpeed(sliders[4].value);
                FillPage();
                return;
            }
            for (int i = 0; i < sliders.Length && i < pageRows.Length; i++)
                if (pageRows[i] >= 0 && Touched(i))
                    SetRow(pageRows[i], sliders[i].value);
            FillPage();
        }
        private bool Touched(int i)
        {
            return i < filled.Length && Mathf.Abs(sliders[i].value - filled[i]) > 1e-6f;
        }
        public void _NextPage()
        {
            page++;
            if (page > Pages())
                page = 0;
            ShowPage();
        }
        public void _NextShader()
        {
            if (places.Length > 1)
                Show((shown + 1) % places.Length);
        }
        public void _NextPreset()
        {
            int n = rowStart.Length;
            if (n == 0 || presets.Length < n)
                return;
            look = (look + 1) % (presets.Length / n);
            UsePreset(look);
        }
        public void _Reset()
        {
            if (page == 0)
            {
                Defaults();
                ApplyQuality();
                Save();
                ShowPage();
                return;
            }
            if (!SameRows() || !Take())
                return;
            for (int i = 0; i < values.Length; i++)
                if (rowPlaces[i] == shown)
                    values[i] = rowStart[i];
            Send();
            Follow();
            ShowPage();
        }
        private int look = -1;
        private int Rows()
        {
            int n = 0;
            for (int i = 0; i < rowPlaces.Length; i++)
                if (rowPlaces[i] == visible)
                    n++;
            return n;
        }
        private int Pages()
        {
            return sliders.Length == 0 ? 0 : (Rows() + sliders.Length - 1) / sliders.Length;
        }
        private void ShowPage()
        {
            if (sliders.Length == 0 || !ready || visible < 0)
                return;
            if (page > Pages())
                page = 0;
            pageRows = new int[sliders.Length];
            int skip = (page - 1) * sliders.Length, at = 0;
            for (int i = 0; i < pageRows.Length; i++)
                pageRows[i] = -1;
            if (page > 0)
                for (int i = 0; i < rowPlaces.Length; i++)
                {
                    if (rowPlaces[i] != visible)
                        continue;
                    if (skip > 0)
                    {
                        skip--;
                        continue;
                    }
                    if (at < pageRows.Length)
                        pageRows[at++] = i;
                }
            FillPage();
        }
        private void Fill(int i, string label, float min, float max, bool whole, float value)
        {
            sliders[i].gameObject.SetActive(true);
            sliders[i].wholeNumbers = whole;
            sliders[i].minValue = min;
            sliders[i].maxValue = max;
            sliders[i].SetValueWithoutNotify(value);
            filled[i] = sliders[i].value;
            labels[i].text = label;
        }
        private void FillPage()
        {
            if (sliders.Length < 5)
                return;
            filling = true;
            if (filled.Length != sliders.Length)
                filled = new float[sliders.Length];
            if (title != null)
                title.text = page == 0 ? "Quality, only for you" : "Look, for everybody";
            if (pageText != null)
                pageText.text = (page + 1) + " / " + (Pages() + 1);
            if (credit != null)
                credit.text = visible < credits.Length ? credits[visible] : "";
            for (int i = 0; i < sliders.Length; i++)
            {
                sliders[i].gameObject.SetActive(false);
                labels[i].text = "";
            }
            if (page == 0)
            {
                Fill(0, "Automatic: " + (myAutomatic ? "on" : "off"), 0, 1, true, myAutomatic ? 1 : 0);
                Fill(1, "Frames per second to reach: " + myTarget, 30, 144, true, myTarget);
                Fill(2, "Resolution: " + Mathf.RoundToInt(myResolution * 100) + "%", 0.25f, 1.5f, false, myResolution);
                Fill(3, mySteps == 0 ? "Most steps: up to the shader" : "Most steps: " + mySteps, 0, 256, true, mySteps);
                Fill(4, "Time speed, for everybody: " + syncedSpeed.ToString("0.00"), 0, 3, false, syncedSpeed);
            }
            else
                for (int i = 0; i < pageRows.Length; i++)
                {
                    int r = pageRows[i];
                    if (r < 0 || r >= applied.Length)
                        continue;
                    bool on = rowKinds[r] == 2;
                    Fill(i, rowNames[r] + ": " + (on ? (applied[r] > 0.5f ? "on" : "off") : applied[r].ToString(rowKinds[r] == 1 ? "0" : "0.###")), rowMin[r], rowMax[r], rowKinds[r] == 1 || on, applied[r]);
                }
            ShowStatus();
            filling = false;
        }
        private void ShowStatus()
        {
            if (status == null)
                return;
            if (page > 0 && timeFrom != 0 && !SameRows())
                status.text = "PC and Quest have different versions of this world, so these cannot be changed here.";
            else
                status.text = myAutomatic && level > 0 ? "Automatic: now at " + Mathf.RoundToInt(CurrentResolution() * 100) + "% resolution" + (Fewer(level) < 1 ? " and fewer steps" : "") : "";
        }
    }
}
