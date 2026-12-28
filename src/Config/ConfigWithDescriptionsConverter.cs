using System;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace PelagusWinds.Config;

public class ConfigWithDescriptionsConverter : JsonConverter
{
    public override bool CanConvert(Type objectType)
    {
        return typeof(IConfigVersion).IsAssignableFrom(objectType);
    }

    public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
    {
        if (value == null)
        {
            writer.WriteNull();
            return;
        }

        JsonContract jsonContract = serializer.ContractResolver.ResolveContract(value.GetType());
        JsonConverter? converter = jsonContract.Converter;
        try
        {
            jsonContract.Converter = null;
            JObject originalObj = JObject.FromObject(value, serializer);
            AddDescriptions(originalObj, value.GetType()).WriteTo(writer);
        }
        finally
        {
            jsonContract.Converter = converter;
        }
    }

    public override object ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
    {
        JObject jObject = JObject.Load(reader);
        RemoveDescriptions(jObject);
        object obj = Activator.CreateInstance(objectType)!;
        using JsonReader reader2 = jObject.CreateReader();
        serializer.Populate(reader2, obj);
        return obj;
    }

    private JObject AddDescriptions(JObject originalObj, Type type)
    {
        JObject jObject = new JObject();
        foreach (PropertyInfo item in from p in type.GetProperties()
                 orderby GetPropertyOrder(p), p.MetadataToken
                 select p)
        {
            JToken? jToken = originalObj[item.Name];
            if (jToken != null)
            {
                string? text = item.GetCustomAttribute<ConfigDescriptionAttribute>()?.Description;
                if (text != null)
                {
                    jObject.Add(item.Name + "_Description", text);
                }
                if (jToken is JObject originalObj2 && item.PropertyType.IsClass && item.PropertyType != typeof(string))
                {
                    JObject value = AddDescriptions(originalObj2, item.PropertyType);
                    jObject.Add(item.Name, value);
                }
                else
                {
                    jObject.Add(item.Name, jToken);
                }
            }
        }
        return jObject;
    }

    private int GetPropertyOrder(PropertyInfo property)
    {
        return property.GetCustomAttribute<JsonPropertyAttribute>()?.Order ?? int.MaxValue;
    }

    private void RemoveDescriptions(JObject obj)
    {
        (from p in obj.Properties()
         where p.Name.EndsWith("_Description")
         select p).ToList().ForEach(p => p.Remove());

        (from p in obj.Properties()
         where p.Value is JObject
         select p).ToList().ForEach(p => RemoveDescriptions((JObject)p.Value));
    }
}
