using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace BuMatrixSecurityRoleAssigner.Core
{
    public class RoleHandoff
    {
        private const string Prefix = "xtbrolehandoff:";
        private const string Version = "1";

        public string Entity { get; set; }

        public Guid Id { get; set; }

        public string Name { get; set; }

        public Guid? BusinessUnitId { get; set; }

        public string BusinessUnitName { get; set; }

        public IReadOnlyList<Guid> RoleIds { get; set; } = new Guid[0];

        /// <summary>
        /// The rows for <see cref="RoleIds"/>. Where business units are classic, one row stands for all copies of
        /// a role.
        /// </summary>
        /// <param name="all">Every role that was read.</param>
        /// <param name="shown">Those that have a row.</param>
        /// <param name="missing">How many of the roles were not read.</param>
        public List<RoleItem> RowsFor(IEnumerable<RoleItem> all, IEnumerable<RoleItem> shown, out int missing)
        {
            var byId = all.ToDictionary(r => r.Id);
            var rows = shown.ToList();
            var ids = RoleIds.Distinct().ToList();
            missing = ids.Count(id => !byId.ContainsKey(id));
            return ids.Where(byId.ContainsKey)
                .Select(id => rows.FirstOrDefault(r => r.Id == id) ?? rows.First(r => r.RootRoleId == byId[id].RootRoleId))
                .Distinct().ToList();
        }

        /// <summary>Builds the handoff for a selected row in the target grid.</summary>
        public static RoleHandoff ForTarget(IAssignmentTarget target)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));

            return new RoleHandoff
            {
                Entity = target.EntityLogicalName,
                Id = target.Id,
                Name = target.Name,
                BusinessUnitId = target.BusinessUnitId == Guid.Empty ? (Guid?)null : target.BusinessUnitId,
                BusinessUnitName = target.BusinessUnitName
            };
        }

        /// <summary>Encodes this handoff as the string to put on <c>MessageBusEventArgs.TargetArgument</c>.</summary>
        public string ToPayload()
        {
            var sb = new StringBuilder(Prefix);
            sb.Append("v=").Append(Version);
            sb.Append("&entity=").Append(Escape(Entity));
            sb.Append("&id=").Append(Id.ToString("D"));
            sb.Append("&name=").Append(Escape(Name));
            if (BusinessUnitId.HasValue)
                sb.Append("&buid=").Append(BusinessUnitId.Value.ToString("D"));
            if (!string.IsNullOrEmpty(BusinessUnitName))
                sb.Append("&bu=").Append(Escape(BusinessUnitName));
            if (RoleIds.Count > 0)
                sb.Append("&roles=").Append(string.Join(",", RoleIds.Select(id => id.ToString("D"))));
            return sb.ToString();
        }

        /// <summary>
        /// Reads a handoff off a <c>MessageBusEventArgs.TargetArgument</c>. Answers false for anything that is
        /// not one of ours.
        /// </summary>
        public static bool TryParse(object payload, out RoleHandoff handoff)
        {
            handoff = null;

            if (!(payload is string text)) return false;
            if (!text.StartsWith(Prefix, StringComparison.Ordinal)) return false;

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in text.Substring(Prefix.Length).Split('&'))
            {
                if (pair.Length == 0) return false;
                var split = pair.IndexOf('=');
                if (split <= 0) return false;
                var key = pair.Substring(0, split);
                if (values.ContainsKey(key)) return false;
                values[key] = pair.Substring(split + 1);
            }

            if (!values.TryGetValue("v", out var version) || version != Version) return false;
            if (!values.TryGetValue("entity", out var rawEntity) ||
                !TryUnescape(rawEntity, out var entity) ||
                (entity != "team" && entity != "systemuser")) return false;
            if (!values.TryGetValue("id", out var rawId)) return false;
            if (!Guid.TryParse(rawId, out var id) || id == Guid.Empty) return false;

            Guid? businessUnitId = null;
            if (values.TryGetValue("buid", out var rawBuId))
            {
                if (!Guid.TryParse(rawBuId, out var buId) || buId == Guid.Empty) return false;
                businessUnitId = buId;
            }

            var roleIds = new List<Guid>();
            if (values.TryGetValue("roles", out var rawRoles))
            {
                foreach (var rawRoleId in rawRoles.Split(','))
                {
                    if (!Guid.TryParse(rawRoleId, out var roleId) || roleId == Guid.Empty) return false;
                    roleIds.Add(roleId);
                }
            }

            string name = null;
            if (values.TryGetValue("name", out var rawName) && !TryUnescape(rawName, out name))
                return false;

            string businessUnitName = null;
            if (values.TryGetValue("bu", out var rawBusinessUnitName) &&
                !TryUnescape(rawBusinessUnitName, out businessUnitName))
                return false;

            handoff = new RoleHandoff
            {
                Entity = entity,
                Id = id,
                Name = name,
                BusinessUnitId = businessUnitId,
                BusinessUnitName = businessUnitName,
                RoleIds = roleIds
            };
            return true;
        }

        private static string Escape(string value) =>
            string.IsNullOrEmpty(value) ? string.Empty : Uri.EscapeDataString(value);

        private static bool TryUnescape(string value, out string result)
        {
            for (var i = 0; i < value.Length; i++)
            {
                if (value[i] != '%') continue;
                if (i + 2 >= value.Length || !IsHex(value[i + 1]) || !IsHex(value[i + 2]))
                {
                    result = null;
                    return false;
                }
                i += 2;
            }

            try
            {
                result = Uri.UnescapeDataString(value);
                return true;
            }
            catch (UriFormatException)
            {
                result = null;
                return false;
            }
        }

        private static bool IsHex(char value) =>
            (value >= '0' && value <= '9') ||
            (value >= 'a' && value <= 'f') ||
            (value >= 'A' && value <= 'F');
    }
}
