using LmpClient.Base.Interface;
using LmpClient.Events;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;
using LmpCommon.Windows;
using System;
using System.Linq;
using UnityEngine;

namespace LmpClient.Base
{
    /// <summary>
    /// Base class for windows.
    /// </summary>
    public abstract class Window<T> : StyleLibrary, IWindow
        where T : IWindow, new()
    {
        #region Fields

        public static T Singleton { get; } = new T();

        public string WindowName { get; } = typeof(T).Name;

        private string Tooltip { get; set; }
        private readonly GUIContent _tipContent = new GUIContent();
        private double _tipTime;

        private bool _display;

        /// <summary>
        /// Set it to true or false to display this window
        /// </summary>
        public virtual bool Display
        {
            get => _display && SettingsSystem.CurrentSettings.DisclaimerAccepted;
            set
            {
                if (!_display && value)
                {
                    _display = true;
                    OnDisplay();
                }
                else if (_display && !value)
                {
                    _display = false;
                    OnHide();
                }
            }
        }

        /// <summary>
        /// We subscribe for the network event changes on the constructor
        /// </summary>
        protected Window() => NetworkEvent.onNetworkStatusChanged.Add(NetworkEventHandler);

        /// <summary>
        /// Handle here what happens to your window when the network status changes.
        /// </summary>
        protected virtual void NetworkEventHandler(ClientState data)
        {
            //Implement your own code
        }

        /// <summary>
        /// Override to write code to execute when window is displayed
        /// </summary>
        public virtual void OnDisplay()
        {
            //Implement your own code
        }

        /// <summary>
        /// Override to write code to execute when window is hide
        /// </summary>
        public virtual void OnHide()
        {
            RemoveWindowLock();
            //Implement your own code
        }


        public bool Initialized { get; set; }

        /// <summary>Whether it was drawn in the last frame, and on a screen of which size</summary>
        private bool _isOpen;
        private int _openedAt;
        private Vector2 _screen;
        /// <summary>Where it opens when nothing is in the way</summary>
        private Rect _wantedPlace;
        private Rect? _placeBeforeDrag;

        /// <summary>Whether it opens somewhere else when something is in the way. The main window does not, the others open beside it</summary>
        protected virtual bool MakesRoom => true;

        private static Vector2 ScreenSize => new Vector2(Ui.Width, Ui.Height);

        #endregion

        #region Methods

        public virtual void Update()
        {
            if (Display && Resizable)
            {
                if (Input.GetMouseButtonUp(0))
                {
                    ResizingWindow = false;
                }

                if (ResizingWindow)
                {
                    WindowRect.width = Ui.Mouse.x - WindowRect.x + 10;
                    WindowRect.height = Ui.Mouse.y - WindowRect.y + 10;
                }
            }

            if (Input.GetMouseButtonDown(0)) _placeBeforeDrag = _isOpen && IsHandle(Ui.Mouse) ? WindowRect : (Rect?)null;
            if (Input.GetMouseButtonUp(0) && _isOpen && _placeBeforeDrag != null) RememberPlace(_placeBeforeDrag.Value);
            //Implement your own code
        }

        public void OnGui()
        {
            if (!Initialized)
            {
                InitializeStyles();
                GUI.skin = Skin;

                //We only set the styles once so we shouldn't worry so much about the memory footprint...
                SetStyles();
                _wantedPlace = WindowRect;
                _screen = ScreenSize;
                _isOpen = false;

                Initialized = true;
            }

            //Always check the window locks
            CheckWindowLock();

            if (!Display)
            {
                _isOpen = false;
                return;
            }

            if (!_isOpen) _openedAt = Time.frameCount;
            // Only after the first time it is known how large it is.
            if (!_isOpen || _screen != ScreenSize || _openedAt == Time.frameCount - 1 && Event.current.type == EventType.Layout) FindPlace();
            _isOpen = true;

            //Use our standard skin for rendering.
            GUI.skin = Skin;

            var matrix = GUI.matrix;
            GUI.matrix = Ui.Matrix;
            //Delegate to children
            DrawGui();
            GUI.matrix = matrix;
        }

        protected abstract void DrawGui();

        private readonly string _lockName = "LMP_" + typeof(T).Name;

        /// <summary>
        /// Outside of a flight a key does nothing while the mouse is over the window. In a flight the vessel can still be steered, and <see cref="TextInput"/> has its own lock.
        /// </summary>
        public virtual void CheckWindowLock() => WindowLock.Set(_lockName, Display && MainSystem.NetworkState >= ClientState.Running &&
            !HighLogic.LoadedSceneIsFlight && WindowRect.Contains(Ui.Mouse) ? WindowLock.Hovering : ControlTypes.None);

        public virtual void RemoveWindowLock() => WindowLock.Set(_lockName, ControlTypes.None);

        /// <summary>
        /// Define here the style and components of your window
        /// </summary>
        public abstract void SetStyles();

        protected virtual bool Resizable { get; } = false;

        protected bool ResizingWindow;

        protected void DrawContent(int windowId)
        {
            DrawCloseButton(OnCloseButton, WindowRect);
            if (Resizable)
            {
                if (GUI.RepeatButton(new Rect(WindowRect.width - 15, WindowRect.height - 15, 10, 10), ResizeIcon, ResizeButtonStyle))
                {
                    ResizingWindow = true;
                }
            }

            DrawWindowContent(windowId);

            if (!string.IsNullOrEmpty(Tooltip))
            {
                //Render it if hovering long enough.
                if (Time.unscaledTime - _tipTime > 0.35f)
                {
                    _tipContent.text = Tooltip;
                    //Nothing outside of the window is drawn, so a long text gets more lines.
                    var width = Mathf.Min(ToolTipStyle.CalcSize(_tipContent).x + 8, WindowRect.width - 10);
                    var height = ToolTipStyle.CalcHeight(_tipContent, width);
                    var mouse = Event.current.mousePosition;
                    var place = new Rect(Mathf.Clamp(mouse.x, 5, WindowRect.width - width - 5), mouse.y > height + 5 ? mouse.y - height - 5 : mouse.y + 20, width, height);
                    GUI.Box(place, GUIContent.none, Skin.window);
                    GUI.Label(place, _tipContent, ToolTipStyle);
                }
            }
            else
            {
                _tipTime = Time.unscaledTime;
            }

            //Collect the Tooltip, if any, in the Paint Event that follows the Layout events.
            //We do this here so we DO NOT change our layout between the two events.
            if (Event.current.type == EventType.Repaint)
            {
                Tooltip = GUI.tooltip;
            }
        }

        protected abstract void DrawWindowContent(int windowId);

        protected virtual void OnCloseButton()
        {
            Display = false;
        }

        protected void DrawCloseButton(Action closeAction, Rect rect)
        {
            var prev = GUI.backgroundColor;
            GUI.backgroundColor = Color.red;

            if (GUI.Button(new Rect(rect.width - 25, 4, 20, 20), CloseIcon, CloseButtonStyle))
            {
                closeAction.Invoke();
            }

            GUI.backgroundColor = prev;
        }

        protected void DrawRefreshButton(Action refreshAction)
        {
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(RefreshIcon)) refreshAction.Invoke();
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        protected void DrawWaitIcon(bool small)
        {
            GUILayout.BeginVertical();
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            GUILayout.Label(small ? WaitIcon : WaitGiantIcon);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.FlexibleSpace();
            GUILayout.EndVertical();
        }

        /// <summary>
        /// A question of another player is in the middle, below KSP's messages and above the vessel.
        /// </summary>
        protected static Rect PlaceOfQuestion(float width, float height) => new Rect((Ui.Width - width) / 2, Ui.Height * 0.28f, width, height);

        /// <summary>
        /// Where the player put it the last time, or a free place
        /// </summary>
        private void FindPlace()
        {
            var screen = ScreenSize;
            if (_screen != screen)
            {
                _wantedPlace.x = WindowPlaces.Position(WindowPlaces.Share(_wantedPlace.x, _wantedPlace.width, _screen.x), _wantedPlace.width, screen.x);
                _wantedPlace.y = WindowPlaces.Position(WindowPlaces.Share(_wantedPlace.y, _wantedPlace.height, _screen.y), _wantedPlace.height, screen.y);
                _screen = screen;
            }

            var chosen = SettingsSystem.CurrentSettings.WindowPlaces.FirstOrDefault(p => p.Name == WindowName);
            if (chosen == null && !MakesRoom)
            {
                WindowRect.position = _wantedPlace.position;
                return;
            }

            if (chosen == null)
            {
                var free = WindowPlaces.Find(AreaOf(new Rect(_wantedPlace.position, WindowRect.size)), screen.x, screen.y, OpenWindows.OthersThan(WindowName), KspScreen.Areas);
                WindowRect.position = new Vector2(free.X, free.Y);
                return;
            }

            if (Resizable) WindowRect.size = new Vector2(Mathf.Min(chosen.Width, screen.x), Mathf.Min(chosen.Height, screen.y));
            WindowRect.x = WindowPlaces.Position(chosen.X, WindowRect.width, screen.x);
            WindowRect.y = WindowPlaces.Position(chosen.Y, WindowRect.height, screen.y);
        }

        /// <summary>The title, and the corner that changes the size</summary>
        private bool IsHandle(Vector2 mouse) => WindowRect.Contains(mouse) &&
                                                (mouse.y < WindowRect.y + TitleHeight || Resizable && mouse.x > WindowRect.xMax - 20 && mouse.y > WindowRect.yMax - 20);

        private void RememberPlace(Rect before)
        {
            if (WindowRect.position == before.position && (!Resizable || WindowRect.size == before.size)) return;

            var places = SettingsSystem.CurrentSettings.WindowPlaces;
            var place = places.FirstOrDefault(p => p.Name == WindowName);
            if (place == null) places.Add(place = new WindowPlace { Name = WindowName });
            place.X = WindowPlaces.Share(WindowRect.x, WindowRect.width, Ui.Width);
            place.Y = WindowPlaces.Share(WindowRect.y, WindowRect.height, Ui.Height);
            place.Width = WindowRect.width;
            place.Height = WindowRect.height;
            SettingsSystem.SaveSettings();
        }

        private static Area AreaOf(Rect place) => new Area(place.x, place.y, place.width, place.height);

        /// <summary>
        /// Every window and every part of it goes through here each time it is drawn. It stays inside the screen, also when it grows
        /// </summary>
        protected Rect FixWindowPos(Rect inputRect)
        {
            if (Input.GetMouseButton(0))
            {
                //While the player drags it, 3/4 of it may leave the screen sideways, but not the title bar
                inputRect.x = Mathf.Clamp(inputRect.x, -3 / 4f * inputRect.width, Ui.Width - 1 / 4f * inputRect.width);
                inputRect.y = Mathf.Clamp(inputRect.y, 0, Ui.Height - 20);
            }
            else
            {
                var inside = WindowPlaces.Inside(AreaOf(inputRect), Ui.Width, Ui.Height);
                inputRect.position = new Vector2(inside.X, inside.Y);
            }

            OpenWindows.Add(WindowName, inputRect);
            return inputRect;
        }

        #endregion
    }
}
