using System;
using System.Collections.Generic;
using System.Linq;
using AddonMirror;

namespace BuMatrixSecurityRoleAssigner.Core
{
    public sealed class Sheet<TData> where TData : class
    {
        private readonly MirrorModel _model;
        private readonly Func<TData, IReadOnlyList<Item>> _whatOf;
        private readonly Func<TData, Rows> _rowsOf;
        private readonly Func<TData, TData, bool> _isSame;
        private readonly Action<TData> _fill;

        private IReadOnlyList<Change> _asked;

        /// <param name="isSame">Whether changes planned on one still mean the same on the other.</param>
        /// <param name="fill">Gives the tabs of the model their rows. Gets null when there is no data any more.</param>
        public Sheet(MirrorModel model, Func<TData, IReadOnlyList<Item>> whatOf, Func<TData, Rows> rowsOf, Func<TData, TData, bool> isSame, Action<TData> fill)
        {
            _model = model;
            _whatOf = whatOf;
            _rowsOf = rowsOf;
            _isSame = isSame;
            _fill = fill;
        }

        public TData Data { get; private set; }

        /// <summary>A load of the connection on screen ended well.</summary>
        public void Loaded(TData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            Show(data, keepsChanges: Data != null && _isSame(Data, data));
        }

        public void Switched() => Show(null, keepsChanges: false);

        private void Show(TData data, bool keepsChanges)
        {
            _asked = null;
            Data = data;
            _fill(data);
            _model.Load(data == null ? new Item[0] : _whatOf(data), data == null ? new Rows() : _rowsOf(data), keepsChanges);
        }

        /// <summary>Something was read again, or was just written. Does nothing without data.</summary>
        /// <param name="update">Puts it into the data.</param>
        /// <param name="isOpen">Which changes are still wanted. Without it all of them.</param>
        public void Read(Action<TData> update, Func<Change, bool> isOpen = null)
        {
            if (Data == null) return;
            _asked = null;
            var open = _model.Changes.Where(change => isOpen?.Invoke(change) != false).ToList();
            update(Data);
            _model.Rebase(_rowsOf(Data), open);
        }

        /// <summary>Asks about the changes as they are now. Returns them, or null if there are none.</summary>
        public IReadOnlyList<Change> Ask() => _asked = Data == null || _model.Changes.Count == 0 ? null : _model.Changes;

        /// <summary>The user has answered. Returns whether the answer is still about what is on screen.</summary>
        public bool Close()
        {
            var isCurrent = _asked != null && ReferenceEquals(_asked, _model.Changes);
            _asked = null;
            return isCurrent;
        }
    }
}
