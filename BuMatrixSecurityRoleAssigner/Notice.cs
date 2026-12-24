using System;
using AddonLook;

namespace BuMatrixSecurityRoleAssigner
{
    /// <summary>
    /// What the line below the toolbar says. A result stays until the next change or load. A hint only stands in
    /// front of it, so a click on a button that can't work yet doesn't cost the user their result.
    /// </summary>
    internal sealed class Notice
    {
        private readonly MessageLine _line;
        private (Tone Tone, string Text, Action Show)? _current;
        private bool _isHint;

        public Notice(MessageLine line, LookButton showButton)
        {
            _line = line;
            showButton.Click += (s, e) => _current?.Show?.Invoke();
        }

        /// <param name="show">Shows everything there is to say about it, if that is more than this sentence.</param>
        public void Say(Tone tone, string text, Action show = null)
        {
            _isHint = false;
            _current = (tone, text, show);
            _line.Say(tone, text, hasButton: show != null);
        }

        /// <summary>What is missing before a button can do something.</summary>
        public void Hint(string text)
        {
            _isHint = true;
            _line.Say(Tone.Info, text);
        }

        /// <summary>The user did something, so the hint is no longer needed.</summary>
        public void EndHint()
        {
            if (!_isHint) return;
            if (_current is var (tone, text, show)) Say(tone, text, show);
            else Clear();
        }

        public void Clear()
        {
            _isHint = false;
            _current = null;
            _line.Visible = false;
        }
    }
}
