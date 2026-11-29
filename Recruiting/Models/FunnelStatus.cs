using System;
using System.Collections.Generic;

namespace Recruiting.Models;

public partial class FunnelStatus
{
    public int Id { get; set; }

    public string Name { get; set; } = null!;

    public virtual ICollection<Application> Applications { get; set; } = new List<Application>();




}
