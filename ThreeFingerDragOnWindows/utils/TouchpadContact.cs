using System;

namespace ThreeFingerDragEngine.utils;

// From  emoacht/RawInput.Touchpad
public struct TouchpadContact : IEquatable<TouchpadContact> {
    public int ContactId{ get; }
    public int X{ get; }
    public int Y{ get; }

    /// <summary>The touchpad reports that this contact is not a finger. Always false if it can't tell.</summary>
    public bool IsPalm{ get; init; }

    /// <summary>False if the touchpad reports that the contact is not on its surface. Only used for display.</summary>
    public bool IsTouching{ get; init; } = true;

    // Raw values, null when the touchpad does not report them.
    public int? Width{ get; init; }
    public int? Height{ get; init; }
    public int? Pressure{ get; init; }

    public TouchpadContact(int contactId, int x, int y){
        (ContactId, X, Y) = (contactId, x, y);
    }

    /// <summary>
    /// Whether this contact is pressed enough. Always true if the touchpad does not report the pressure.
    /// </summary>
    public bool IsPressed(int minPressure) => Pressure == null || Pressure >= minPressure;

    public override bool Equals(object obj){
        return obj is TouchpadContact other && Equals(other);
    }

    public bool Equals(TouchpadContact other){
        return ContactId == other.ContactId && X == other.X && Y == other.Y;
    }

    public static bool operator ==(TouchpadContact a, TouchpadContact b){
        return a.Equals(b);
    }

    public static bool operator !=(TouchpadContact a, TouchpadContact b){
        return !(a == b);
    }

    public override int GetHashCode(){
        return (ContactId, X, Y).GetHashCode();
    }

    public override string ToString(){
        var text = $"#{ContactId} ({X}, {Y})";
        if(Width.HasValue || Height.HasValue) text += $" size {Width}x{Height}";
        if(Pressure.HasValue) text += $" pressure {Pressure}";
        if(!IsTouching) text += " not touching";
        return IsPalm ? text + " palm" : text;
    }

    public float GetDist2D(TouchpadContact contact){
        return (float) Math.Sqrt(Math.Pow(contact.X - X, 2) + Math.Pow(contact.Y - Y, 2));
    }
}

// From  emoacht/RawInput.Touchpad
internal class TouchpadContactCreator {
    public int? ContactId{ get; set; }
    public int? X{ get; set; }
    public int? Y{ get; set; }
    public bool IsPalm{ get; set; }
    public bool IsTouching{ get; set; } = true;
    public int? Width{ get; set; }
    public int? Height{ get; set; }
    public int? Pressure{ get; set; }

    public bool TryCreate(out TouchpadContact contact){
        if(ContactId.HasValue && X.HasValue && Y.HasValue){
            contact = new TouchpadContact(ContactId.Value, X.Value, Y.Value){
                IsPalm = IsPalm,
                IsTouching = IsTouching,
                Width = Width,
                Height = Height,
                Pressure = Pressure
            };
            return true;
        }

        contact = default;
        return false;
    }

    public void Clear(){
        ContactId = null;
        X = null;
        Y = null;
        IsPalm = false;
        IsTouching = true;
        Width = null;
        Height = null;
        Pressure = null;
    }
}
