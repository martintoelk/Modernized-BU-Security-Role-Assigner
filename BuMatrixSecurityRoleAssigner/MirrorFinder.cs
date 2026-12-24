using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AddonLook
{
    /// <summary>One result: what it is called, what is said about it, and what it stands for.</summary>
    internal sealed class Found
    {
        public Found(string name, string note, object value)
        {
            Name = name;
            Note = note;
            Value = value;
        }

        public string Name { get; }

        public string Note { get; }

        public object Value { get; }
    }

    /// <summary>
    /// Finds one row of everything: type, arrow keys, Enter. Escape closes it. The same file in every XrmToolBox tool:
    /// change it in the design, not here.
    /// </summary>
    internal sealed class Finder : Form
    {
        private readonly FindBox _box = new FindBox { Ground = Look.Surface };
        private readonly FoundList _list = new FoundList();
        private readonly Label _none = new Label { Text = "Nothing found", AutoSize = false, Visible = false };
        private readonly Func<string, IReadOnlyList<Found>> _find;

        /// <summary>Null if nothing was chosen.</summary>
        public static Found Ask(IWin32Window owner, string title, Func<string, IReadOnlyList<Found>> find)
        {
            using (var finder = new Finder(title, find))
                return finder.ShowDialog(owner) == DialogResult.OK ? finder._list.Current : null;
        }

        private Finder(string title, Func<string, IReadOnlyList<Found>> find)
        {
            _find = find;
            Text = title;
            Font = Look.Body;
            BackColor = Look.IsOn ? Look.Surface : SystemColors.Control;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            ShowInTaskbar = ShowIcon = MinimizeBox = MaximizeBox = false;
            ClientSize = new Size(this.Px(540), this.Px(400));
            MinimumSize = new Size(this.Px(300), this.Px(240));
            KeyPreview = true;
            _box.Say(title, title);
            _list.AccessibleName = "Results";
            _none.Font = Look.Body;
            Controls.Add(_box);
            Controls.Add(_none);
            Controls.Add(_list);
            _box.TextChanged += (s, e) => Fill();
            _list.Chosen += (s, e) => Choose();
            Fill();
        }

        private void Fill()
        {
            _list.Fill(_find(_box.Text), _box.Text);
            _none.Visible = _list.VirtualListSize == 0;
            _box.Box.AccessibleDescription = _none.Visible ? _none.Text : $"{_list.VirtualListSize:N0} results. Arrow down goes to them.";
        }

        private void Choose()
        {
            if (_list.Current != null) DialogResult = DialogResult.OK;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _list.FocusRow(0);
            _box.Start();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) DialogResult = DialogResult.Cancel;
            else if (keys == Keys.Enter) Choose();
            else if (keys == Keys.Down && _box.ContainsFocus)
            {
                // The first one is marked already, because Enter takes it.
                _list.Focus();
                _list.FocusRow(Math.Min(1, _list.VirtualListSize - 1));
            }
            else if (keys == Keys.Up && _list.Focused && _list.FocusedIndex <= 0) _box.Start();
            else return base.ProcessCmdKey(ref msg, keys);
            return true;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_none == null) return;
            var edge = this.Px(12);
            _box.SetBounds(edge, edge, ClientSize.Width - 2 * edge, this.Px(38));
            _list.SetBounds(edge / 2, _box.Bottom + edge / 2, ClientSize.Width - edge, ClientSize.Height - _box.Bottom - edge);
            _none.SetBounds(edge + this.Px(6), _box.Bottom + edge, _box.Width, this.Px(24));
        }

        private sealed class FoundList : RowList
        {
            private IReadOnlyList<Found> _all = new Found[0];
            private string _search = "";

            public FoundList()
            {
                HeaderStyle = ColumnHeaderStyle.None;
                MultiSelect = false;
                Columns.Add("");
            }

            public event EventHandler Chosen;

            public Found Current => SelectedIndices.Count > 0 && SelectedIndices[0] < _all.Count ? _all[SelectedIndices[0]] : null;

            protected override int RowCount => _all.Count;

            public void Fill(IReadOnlyList<Found> all, string search)
            {
                _search = search;
                Swap(() => _all = all, keepsPlace: false);
            }

            protected override string NameOf(int index) => _all[index].Name;

            protected override string FullText(int index) => _all[index].Name + "\n" + _all[index].Note;

            protected override ListViewItem MakeItem(int index) => new ListViewItem(_all[index].Note.Length > 0 ? $"{_all[index].Name}, {_all[index].Note}" : _all[index].Name);

            protected override bool IsCut(int index) => Draw.WidthOf(_all[index].Name, Look.Strong) + Draw.WidthOf(_all[index].Note, Look.Small) + this.Px(60) > Columns[0].Width;

            protected override void OnMouseClick(MouseEventArgs e)
            {
                base.OnMouseClick(e);
                if (e.Button == MouseButtons.Left && Current != null) Chosen?.Invoke(this, EventArgs.Empty);
            }

            protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
            {
                if (e.ItemIndex >= _all.Count) return;
                var one = _all[e.ItemIndex];
                Draw.Choice(e.Graphics, RowBounds(e.Bounds), Ground, one.Name, one.Note, "", false, _search, e.Item.Selected, false, IsHot(e.ItemIndex), false);
            }

            protected override void OnSizeChanged(EventArgs e)
            {
                base.OnSizeChanged(e);
                Columns[0].Width = Math.Max(1, Width - SystemInformation.VerticalScrollBarWidth - 4);
            }
        }
    }
}
