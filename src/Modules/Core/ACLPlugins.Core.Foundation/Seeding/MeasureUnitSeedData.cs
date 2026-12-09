using System.Collections.Generic;
using ACL.SharedEntities;

namespace ACLPlugins.Core.Foundation.Seeding
{
    /// <summary>
    /// 常用计量单位种子（与物料默认 pcs 等编码对齐，便于其他模块 Lookup）。
    /// </summary>
    public static class MeasureUnitSeedData
    {
        public static IReadOnlyList<MeasureUnit> CreateDefaultUnits()
        {
            var list = new List<MeasureUnit>();
            var order = 10;

            void Add(string code, string name, MeasureUnitCategory category, int precision, string? symbol = null)
            {
                list.Add(new MeasureUnit
                {
                    Code = code,
                    Name = name,
                    Symbol = symbol ?? code,
                    Category = category,
                    Precision = precision,
                    IsEnabled = true,
                    SortOrder = order
                });
                order += 10;
            }

            Add("pcs", "件", MeasureUnitCategory.Quantity, 0);
            Add("set", "套", MeasureUnitCategory.Quantity, 0);
            Add("box", "箱", MeasureUnitCategory.Quantity, 0);
            Add("kg", "千克", MeasureUnitCategory.Weight, 3);
            Add("g", "克", MeasureUnitCategory.Weight, 2);
            Add("t", "吨", MeasureUnitCategory.Weight, 3);
            Add("m", "米", MeasureUnitCategory.Length, 3);
            Add("cm", "厘米", MeasureUnitCategory.Length, 2);
            Add("mm", "毫米", MeasureUnitCategory.Length, 1);
            Add("m2", "平方米", MeasureUnitCategory.Area, 4);
            Add("m3", "立方米", MeasureUnitCategory.Volume, 4);
            Add("l", "升", MeasureUnitCategory.Volume, 3);
            Add("ml", "毫升", MeasureUnitCategory.Volume, 1);
            Add("h", "小时", MeasureUnitCategory.Time, 2);
            Add("min", "分钟", MeasureUnitCategory.Time, 0);

            return list;
        }
    }
}
