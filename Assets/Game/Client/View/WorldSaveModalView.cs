using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Client.View
{
    /// <summary>
    /// 世界存档列表里的新建 / 重命名 / 删除确认弹窗（Panel/WorldSaveListPanel 的 Modal 子物体）的 View 层脚本。
    /// 两种形态：输入名字（NameInput 显示）或确认消息（MessageLabel 显示）。
    /// </summary>
    public sealed class WorldSaveModalView : MonoBehaviour
    {
        public TextMeshProUGUI TitleLabel;
        public TextMeshProUGUI MessageLabel;
        public TMP_InputField NameInput;
        public TextMeshProUGUI ErrorLabel;
        public TextMeshProUGUI ConfirmLabel;
        public Button ConfirmButton;
        public Button CancelButton;

        public bool IsVisible => gameObject.activeSelf;

        /// <summary>当前输入框里的文本。</summary>
        public string InputName => NameInput != null ? NameInput.text : string.Empty;

        /// <summary>显示「输入名字」形态（新建 / 重命名），并聚焦输入框。</summary>
        public void ShowInput(string title, string confirmText, string inputText)
        {
            gameObject.SetActive(true);
            if (TitleLabel != null) TitleLabel.text = title;
            if (ConfirmLabel != null) ConfirmLabel.text = confirmText;
            if (ErrorLabel != null) ErrorLabel.text = string.Empty;
            if (MessageLabel != null) MessageLabel.gameObject.SetActive(false);
            if (NameInput != null)
            {
                NameInput.gameObject.SetActive(true);
                NameInput.text = inputText ?? string.Empty;
                NameInput.ActivateInputField();
            }
        }

        /// <summary>显示「确认消息」形态（删除确认），并把选中对象切到确认按钮。</summary>
        public void ShowMessage(string title, string confirmText, string message)
        {
            gameObject.SetActive(true);
            if (TitleLabel != null) TitleLabel.text = title;
            if (ConfirmLabel != null) ConfirmLabel.text = confirmText;
            if (ErrorLabel != null) ErrorLabel.text = string.Empty;
            if (NameInput != null) NameInput.gameObject.SetActive(false);
            if (MessageLabel != null)
            {
                MessageLabel.gameObject.SetActive(true);
                MessageLabel.text = message ?? string.Empty;
            }
            if (EventSystem.current != null && ConfirmButton != null)
                EventSystem.current.SetSelectedGameObject(ConfirmButton.gameObject);
        }

        /// <summary>在输入框下方显示错误原因（红字）。</summary>
        public void ShowError(string message)
        {
            if (ErrorLabel != null)
                ErrorLabel.text = message ?? string.Empty;
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }
    }
}