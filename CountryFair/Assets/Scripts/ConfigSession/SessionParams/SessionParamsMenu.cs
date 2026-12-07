using Oculus.Interaction.Surfaces;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Session parameters panel of a <see cref="ConfigTent"/>, used through ray interaction in the session configuration scene.
///
/// Holds three parameters: the number of repetitions and the session time (each changed with a <c>-</c> / <c>+</c>
/// button pair and clamped to its range) and the affected arm (chosen in a dropdown). The current values are exposed
/// through <see cref="Repetitions"/>, <see cref="SessionTimeMinutes"/> and <see cref="IsLeftArmAffected"/>.
/// </summary>
public class SessionParamsMenu : MonoBehaviour
{
    /// <summary>How the therapist wants the game difficulty to change in the session. The order matches the dropdown options.</summary>
    public enum DIFFICULTY_CHANGE
    {
        DECREASE,
        KEEP,
        INCREASE
    }

    /// <summary>Index of the "left arm" option in the affected arm dropdown (the other option is the right arm).</summary>
    private const int LeftArmOptionIndex = 0;

    /// <summary>Portuguese labels of the affected arm dropdown options; the left arm is at <see cref="LeftArmOptionIndex"/>.</summary>
    private static readonly List<string> AffectedArmOptions = new() { "Esquerdo", "Direito" };

    /// <summary>
    /// Portuguese labels of the dropdown options, indexed by <see cref="DIFFICULTY_CHANGE"/>. They match the words of the
    /// survivors' files (<c>ConfigSessionStrokeSurvivorsFiles/*.md</c>), without the symbols.
    /// </summary>
    private static readonly List<string> DifficultyChangeOptions = new() { "Baixar", "Manter", "Subir" };

    /// <summary>
    /// Affected arm shared by every tent: it belongs to the survivor, not to a mini-game, so changing it in one panel
    /// changes it in all of them.
    /// </summary>
    private static bool s_isLeftArmAffected = true;

    /// <summary>Raised when <see cref="s_isLeftArmAffected"/> changes, so every panel refreshes its dropdown.</summary>
    private static event Action AffectedArmChanged;

    /// <summary>Resets the shared affected arm when entering Play Mode with domain reload disabled.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_isLeftArmAffected = true;
        AffectedArmChanged = null;
    }

    [Header("Parameters")]
    /// <summary>Number of repetitions (1 to 5).</summary>
    [SerializeField]
    private SessionClampedParameter _repetitions = new(1, 5, 1, 1);

    /// <summary>Maximum session time per tent in minutes (1 to 15, in steps of 1).</summary>
    [SerializeField]
    private SessionClampedParameter _sessionTime = new(1, 15, 1, 1);

    /// <summary>Dropdown where the affected arm is chosen; its options are filled in <see cref="Awake"/>.</summary>
    [SerializeField]
    private TMP_Dropdown _affectedArmDropdown;

    /// <summary>Dropdown where the game difficulty change is chosen; its options are filled in <see cref="Awake"/>.</summary>
    [SerializeField]
    private TMP_Dropdown _difficultyDropdown;

    [Header("Events")]
    /// <summary>Raised every time one of the parameters is changed by the player (wired to <see cref="ConfigTent.NotifyConfigChanged"/>).</summary>
    [SerializeField]
    private UnityEvent _onParamsChanged;

    /// <summary>Current number of repetitions.</summary>
    public int Repetitions => _repetitions.Value;

    /// <summary>Current session time, in minutes.</summary>
    public int SessionTimeMinutes => _sessionTime.Value;

    /// <summary>True if the affected arm is the left one, false if it is the right one (same value in every tent).</summary>
    public bool IsLeftArmAffected => s_isLeftArmAffected;

    /// <summary>Currently selected difficulty change (keeps the difficulty by default).</summary>
    public DIFFICULTY_CHANGE DifficultyChange { get; private set; } = DIFFICULTY_CHANGE.KEEP;

    /// <summary>Mini-game of the <see cref="ConfigTent"/> this panel belongs to: the key of its parameters on the web app.</summary>
    private GameManager.MiniGames _miniGame;

    /// <summary>Validates the references, sets the default values and fills the dropdown. Clicks are NOT listened to in code: the buttons' <c>On Click</c> and the dropdowns' value events are wired in the Inspector to the public methods below (the ray reaches them through the single ray interaction of the tent canvas).</summary>
    private void Awake()
    {
        if (!AreParameterReferencesAssigned(_repetitions, nameof(_repetitions)) ||
            !AreParameterReferencesAssigned(_sessionTime, nameof(_sessionTime)) ||
            !Utils.RequireAssigned(_affectedArmDropdown, nameof(_affectedArmDropdown), this) ||
            !Utils.RequireAssigned(_difficultyDropdown, nameof(_difficultyDropdown), this))
        {
            return;
        }

        ConfigTent tent = GetComponentInParent<ConfigTent>(true);

        if (!Utils.RequireAssigned(tent, nameof(ConfigTent), this))
        {
            return;
        }

        _miniGame = tent.MiniGame;

        InitializeParameter(_repetitions);
        InitializeParameter(_sessionTime);

        _affectedArmDropdown.ClearOptions();
        _affectedArmDropdown.AddOptions(AffectedArmOptions);
        _affectedArmDropdown.SetValueWithoutNotify(IsLeftArmAffected ? LeftArmOptionIndex : 1 - LeftArmOptionIndex);

        _difficultyDropdown.ClearOptions();
        _difficultyDropdown.AddOptions(DifficultyChangeOptions);
        _difficultyDropdown.SetValueWithoutNotify((int)DifficultyChange);

        SetUpRayArea();

        // Subscribed for the whole lifetime (not OnEnable) so a panel hidden while its tent is grabbed still follows changes.
        AffectedArmChanged += RefreshAffectedArm;

        // The parameters only hold their default values from here on: if the tent read them before this Awake, resend them.
        _onParamsChanged.Invoke();
    }

    /// <summary>Name of the tent's ray interaction (child of this panel) whose surface is resized with the difficulty list.</summary>
    private const string RayInteractionName = "ISDK_RayCanvasInteraction";

    /// <summary>Extra height, below the panel, that the ray surface covers while the difficulty list is open.</summary>
    private const float ListExtraHeight = 160f;

    /// <summary>Rect of the ray interaction; its surface follows it.</summary>
    private RectTransform _rayRect;

    /// <summary>Clipper that bounds the ray surface.</summary>
    private BoundsClipper _rayClipper;

    /// <summary>
    /// Makes the ray surface cover only the visible panel, and grow downwards just while the difficulty list is open.
    /// Otherwise the invisible strip below the panel would take the pinches meant for what is behind it.
    /// </summary>
    private void SetUpRayArea()
    {
        Transform ray = transform.Find(RayInteractionName);

        _rayRect = ray != null ? ray as RectTransform : null;
        _rayClipper = ray != null ? ray.GetComponentInChildren<BoundsClipper>(true) : null;

        if (!Utils.RequireAssigned(_rayRect, RayInteractionName, this) ||
            !Utils.RequireAssigned(_rayClipper, nameof(BoundsClipper), this))
        {
            return;
        }

        if (_difficultyDropdown is SessionParamDropdown dropdown)
        {
            dropdown.ExpandedChanged += ResizeRayArea;
        }

        ResizeRayArea(false);
    }

    /// <summary>Sets the ray surface to the panel, plus <see cref="ListExtraHeight"/> below it when the list is open.</summary>
    private void ResizeRayArea(bool listOpen)
    {
        float extra = listOpen ? ListExtraHeight : 0f;
        float panelHeight = ((RectTransform)transform).rect.height;

        _rayRect.sizeDelta = new Vector2(0f, extra);
        _rayRect.anchoredPosition = new Vector2(0f, -extra / 2f);

        _rayClipper.Position = Vector3.zero;
        _rayClipper.Size = new Vector3(_rayClipper.Size.x, panelHeight + extra, _rayClipper.Size.z);
    }

    /// <summary>
    /// Registers with <see cref="ConnectToWebApp"/> at runtime (not in the Inspector: it is <c>DontDestroyOnLoad</c>,
    /// this panel is not, same reason as <c>TentPlaceHolderManager.Start()</c>) and reports the starting values, so
    /// the web app's panels begin in sync with the headset.
    /// </summary>
    private void Start()
    {
        ConnectToWebApp webApp = ConnectToWebApp.Instance;

        if (webApp == null)
        {
            return;
        }

        webApp.updateTentParams.AddListener(ApplyRemoteParams);
        webApp.updateAffectedArm.AddListener(ApplyRemoteAffectedArm);
        webApp.joinedRoom.AddListener(SendStateToWebApp);

        SendStateToWebApp();
    }

    /// <summary>
    /// Reports this tent's parameters and the shared affected arm. Called on <see cref="Start"/> and on every
    /// (re)join of the room, so the web app always starts from the headset's values.
    /// </summary>
    private void SendStateToWebApp()
    {
        SendParamsToWebApp();

        if (ConnectToWebApp.Instance != null)
        {
            ConnectToWebApp.Instance.UpdateAffectedArm(IsLeftArmAffected);
        }
    }

    /// <summary>Stops following the shared affected arm and the web app.</summary>
    private void OnDestroy()
    {
        AffectedArmChanged -= RefreshAffectedArm;

        ConnectToWebApp webApp = ConnectToWebApp.Instance;

        if (webApp == null)
        {
            return;
        }

        webApp.updateTentParams.RemoveListener(ApplyRemoteParams);
        webApp.updateAffectedArm.RemoveListener(ApplyRemoteAffectedArm);
        webApp.joinedRoom.RemoveListener(SendStateToWebApp);
    }

    /// <summary>Sends this tent's parameters to the web app (see <see cref="ConnectToWebApp.UpdateTentParams"/>).</summary>
    private void SendParamsToWebApp()
    {
        if (ConnectToWebApp.Instance == null)
        {
            return;
        }

        ConnectToWebApp.Instance.UpdateTentParams(new TentParamsMessage
        {
            miniGame = _miniGame.ToString(),
            repetitions = Repetitions,
            sessionTimeMinutes = SessionTimeMinutes,
            difficultyChange = DifficultyChange.ToString()
        });
    }

    /// <summary>
    /// Shows parameters changed on the web app. Messages for other tents are ignored (every panel listens to the
    /// same event). Nothing is sent back: this path never goes through <see cref="SendParamsToWebApp"/>, and the room
    /// does not relay a message to its sender, so there is no echo.
    /// </summary>
    /// <param name="message">Parameters relayed by the room, already validated by the server.</param>
    private void ApplyRemoteParams(TentParamsMessage message)
    {
        if (message == null || !string.Equals(message.miniGame, _miniGame.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _repetitions.Set(message.repetitions);
        _sessionTime.Set(message.sessionTimeMinutes);

        if (Enum.TryParse(message.difficultyChange, true, out DIFFICULTY_CHANGE difficultyChange))
        {
            DifficultyChange = difficultyChange;
            _difficultyDropdown.SetValueWithoutNotify((int)difficultyChange);
        }

        _onParamsChanged.Invoke();
    }

    /// <summary>
    /// Shows the affected arm changed on the web app. Every panel receives it, but the shared value is only changed
    /// (and <see cref="AffectedArmChanged"/> raised) by the first one; nothing is sent back.
    /// </summary>
    private static void ApplyRemoteAffectedArm(bool isLeft)
    {
        if (s_isLeftArmAffected == isLeft)
        {
            return;
        }

        s_isLeftArmAffected = isLeft;

        AffectedArmChanged?.Invoke();
    }

    /// <summary>Shows the shared affected arm in this panel's dropdown and reports the tent's new configuration.</summary>
    private void RefreshAffectedArm()
    {
        _affectedArmDropdown.SetValueWithoutNotify(IsLeftArmAffected ? LeftArmOptionIndex : 1 - LeftArmOptionIndex);

        _onParamsChanged.Invoke();
    }

    /// <summary>Keeps the parameter ranges consistent while they are edited in the Inspector.</summary>
    private void OnValidate()
    {
        _repetitions?.Validate();
        _sessionTime?.Validate();
    }

    /// <summary>Sets the parameter to its default value.</summary>
    private static void InitializeParameter(SessionClampedParameter parameter)
    {
        parameter.Set(parameter.defaultValue);
    }

    /// <summary>Checks that the buttons and the value text of a parameter are assigned.</summary>
    private bool AreParameterReferencesAssigned(SessionClampedParameter parameter, string parameterName)
    {
        return Utils.RequireAssigned(parameter.decreaseButton, $"{parameterName}.{nameof(parameter.decreaseButton)}", this) &&
               Utils.RequireAssigned(parameter.increaseButton, $"{parameterName}.{nameof(parameter.increaseButton)}", this) &&
               Utils.RequireAssigned(parameter.valueText, $"{parameterName}.{nameof(parameter.valueText)}", this);
    }

    /// <summary>
    /// Inspector entry point of the <c>-</c> / <c>+</c> buttons of the repetitions parameter.
    /// </summary>
    /// <param name="increase">True to increase the value by one step, false to decrease it.</param>
    public void ChangeRepetitions(bool increase)
    {
        ChangeParameter(_repetitions, increase);

        _onParamsChanged.Invoke();
        SendParamsToWebApp();
    }

    /// <summary>
    /// Inspector entry point of the <c>-</c> / <c>+</c> buttons of the session time parameter.
    /// </summary>
    /// <param name="increase">True to increase the value by one step, false to decrease it.</param>
    public void ChangeSessionTime(bool increase)
    {
        ChangeParameter(_sessionTime, increase);

        _onParamsChanged.Invoke();
        SendParamsToWebApp();
    }

    /// <summary>Increases or decreases a stepped parameter.</summary>
    private static void ChangeParameter(SessionClampedParameter parameter, bool increase)
    {
        if (increase)
        {
            parameter.Increase();

            return;
        }
       
        parameter.Decrease();
    }

    /// <summary>
    /// Inspector entry point of the affected arm dropdown (wire it to the <c>Is First Option Selected (Boolean)</c> event
    /// of the <see cref="SessionParamDropdown"/>, using the dynamic-bool variant). The first option is the left arm.
    /// The value is shared, so every tent's panel is updated (see <see cref="RefreshAffectedArm"/>).
    /// </summary>
    /// <param name="isLeft">True if the left arm was selected, false if the right arm was.</param>
    public void OnAffectedArmChanged(bool isLeft)
    {
        s_isLeftArmAffected = isLeft;

        AffectedArmChanged?.Invoke();

        if (ConnectToWebApp.Instance != null)
        {
            ConnectToWebApp.Instance.UpdateAffectedArm(isLeft);
        }
    }

    /// <summary>
    /// Inspector entry point of the difficulty dropdown (wire it to its <c>On Value Changed (Int32)</c> event,
    /// using the dynamic-int variant).
    /// </summary>
    /// <param name="optionIndex">Index of the selected dropdown option.</param>
    public void OnDifficultyChanged(int optionIndex)
    {
        int lastOption = Enum.GetValues(typeof(DIFFICULTY_CHANGE)).Length - 1;

        DifficultyChange = (DIFFICULTY_CHANGE)Mathf.Clamp(optionIndex, 0, lastOption);

        _onParamsChanged.Invoke();
        SendParamsToWebApp();
    }
}
