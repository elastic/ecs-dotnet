// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

/*
IMPORTANT NOTE
==============
This file has been generated. 
If you wish to submit a PR please modify the original csharp file and submit the PR with that change. Thanks!
*/

// ReSharper disable RedundantUsingDirective
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Text.Json.Serialization;
using Elastic.CommonSchema.Serialization;

#nullable enable
namespace Elastic.CommonSchema
{
	///<inheritdoc cref="BaseFieldSet"/>
	public partial class EcsDocument : BaseFieldSet , IAs, ICodeSignature, IElf, IEntity, IGeo, IGroup, IHash, IMacho, IOs, IPe, IRisk, IUser, IVlan, IX509
	{

		/// <summary>
		/// Elastic Common Schema version 9.3.0
		/// </summary>
		public static string Version => "9.3.0";

		/// <summary>
		/// Container for additional metadata against this event.
		/// <para/>
		/// When working with unknown fields use <see cref="AssignField"/>. <br/>
		/// <para> This will try to assign valid ECS fields to their respective property 
		/// Failing that it will assign strings to <see cref="Labels"/> and everything else to <see cref="Metadata"/> </para>
		/// </summary>
		[JsonPropertyName("metadata"), DataMember(Name = "metadata")]
		[JsonConverter(typeof(MetadataDictionaryConverter))]
		public MetadataDictionary? Metadata { get; set; }


		///<summary>agent</summary>
		[JsonPropertyName("agent"), DataMember(Name = "agent")]
		public Agent? Agent { get; set; }

		///<summary>as</summary>
		[JsonPropertyName("as"), DataMember(Name = "as")]
		public As? As { get; set; }

		///<summary>client</summary>
		[JsonPropertyName("client"), DataMember(Name = "client")]
		public Client? Client { get; set; }

		///<summary>cloud</summary>
		[JsonPropertyName("cloud"), DataMember(Name = "cloud")]
		public Cloud? Cloud { get; set; }

		///<summary>code_signature</summary>
		[JsonPropertyName("code_signature"), DataMember(Name = "code_signature")]
		public CodeSignature? CodeSignature { get; set; }

		///<summary>container</summary>
		[JsonPropertyName("container"), DataMember(Name = "container")]
		public Container? Container { get; set; }

		///<summary>data_stream</summary>
		[JsonPropertyName("data_stream"), DataMember(Name = "data_stream")]
		public DataStream? DataStream { get; set; }

		///<summary>destination</summary>
		[JsonPropertyName("destination"), DataMember(Name = "destination")]
		public Destination? Destination { get; set; }

		///<summary>device</summary>
		[JsonPropertyName("device"), DataMember(Name = "device")]
		public Device? Device { get; set; }

		///<summary>dll</summary>
		[JsonPropertyName("dll"), DataMember(Name = "dll")]
		public Dll? Dll { get; set; }

		///<summary>dns</summary>
		[JsonPropertyName("dns"), DataMember(Name = "dns")]
		public Dns? Dns { get; set; }

		///<summary>ecs</summary>
		[JsonPropertyName("ecs"), DataMember(Name = "ecs")]
		public Ecs? Ecs { get; set; }

		///<summary>elf</summary>
		[JsonPropertyName("elf"), DataMember(Name = "elf")]
		public Elf? Elf { get; set; }

		///<summary>email</summary>
		[JsonPropertyName("email"), DataMember(Name = "email")]
		public Email? Email { get; set; }

		///<summary>entity</summary>
		[JsonPropertyName("entity"), DataMember(Name = "entity")]
		public Entity? Entity { get; set; }

		///<summary>error</summary>
		[JsonPropertyName("error"), DataMember(Name = "error")]
		public Error? Error { get; set; }

		///<summary>event</summary>
		[JsonPropertyName("event"), DataMember(Name = "event")]
		public Event? Event { get; set; }

		///<summary>faas</summary>
		[JsonPropertyName("faas"), DataMember(Name = "faas")]
		public Faas? Faas { get; set; }

		///<summary>file</summary>
		[JsonPropertyName("file"), DataMember(Name = "file")]
		public File? File { get; set; }

		///<summary>gen_ai</summary>
		[JsonPropertyName("gen_ai"), DataMember(Name = "gen_ai")]
		public GenAi? GenAi { get; set; }

		///<summary>geo</summary>
		[JsonPropertyName("geo"), DataMember(Name = "geo")]
		public Geo? Geo { get; set; }

		///<summary>group</summary>
		[JsonPropertyName("group"), DataMember(Name = "group")]
		public Group? Group { get; set; }

		///<summary>hash</summary>
		[JsonPropertyName("hash"), DataMember(Name = "hash")]
		public Hash? Hash { get; set; }

		///<summary>host</summary>
		[JsonPropertyName("host"), DataMember(Name = "host")]
		public Host? Host { get; set; }

		///<summary>http</summary>
		[JsonPropertyName("http"), DataMember(Name = "http")]
		public Http? Http { get; set; }

		///<summary>interface</summary>
		[JsonPropertyName("interface"), DataMember(Name = "interface")]
		public Interface? Interface { get; set; }

		///<summary>log</summary>
		[JsonPropertyName("log"), DataMember(Name = "log")]
		public Log? Log { get; set; }

		///<summary>macho</summary>
		[JsonPropertyName("macho"), DataMember(Name = "macho")]
		public Macho? Macho { get; set; }

		///<summary>network</summary>
		[JsonPropertyName("network"), DataMember(Name = "network")]
		public Network? Network { get; set; }

		///<summary>observer</summary>
		[JsonPropertyName("observer"), DataMember(Name = "observer")]
		public Observer? Observer { get; set; }

		///<summary>orchestrator</summary>
		[JsonPropertyName("orchestrator"), DataMember(Name = "orchestrator")]
		public Orchestrator? Orchestrator { get; set; }

		///<summary>organization</summary>
		[JsonPropertyName("organization"), DataMember(Name = "organization")]
		public Organization? Organization { get; set; }

		///<summary>os</summary>
		[JsonPropertyName("os"), DataMember(Name = "os")]
		public Os? Os { get; set; }

		///<summary>package</summary>
		[JsonPropertyName("package"), DataMember(Name = "package")]
		public Package? Package { get; set; }

		///<summary>pe</summary>
		[JsonPropertyName("pe"), DataMember(Name = "pe")]
		public Pe? Pe { get; set; }

		///<summary>process</summary>
		[JsonPropertyName("process"), DataMember(Name = "process")]
		public Process? Process { get; set; }

		///<summary>registry</summary>
		[JsonPropertyName("registry"), DataMember(Name = "registry")]
		public Registry? Registry { get; set; }

		///<summary>related</summary>
		[JsonPropertyName("related"), DataMember(Name = "related")]
		public Related? Related { get; set; }

		///<summary>risk</summary>
		[JsonPropertyName("risk"), DataMember(Name = "risk")]
		public Risk? Risk { get; set; }

		///<summary>rule</summary>
		[JsonPropertyName("rule"), DataMember(Name = "rule")]
		public Rule? Rule { get; set; }

		///<summary>server</summary>
		[JsonPropertyName("server"), DataMember(Name = "server")]
		public Server? Server { get; set; }

		///<summary>service</summary>
		[JsonPropertyName("service"), DataMember(Name = "service")]
		public Service? Service { get; set; }

		///<summary>source</summary>
		[JsonPropertyName("source"), DataMember(Name = "source")]
		public Source? Source { get; set; }

		///<summary>threat</summary>
		[JsonPropertyName("threat"), DataMember(Name = "threat")]
		public Threat? Threat { get; set; }

		///<summary>tls</summary>
		[JsonPropertyName("tls"), DataMember(Name = "tls")]
		public Tls? Tls { get; set; }

		///<summary>url</summary>
		[JsonPropertyName("url"), DataMember(Name = "url")]
		public Url? Url { get; set; }

		///<summary>user</summary>
		[JsonPropertyName("user"), DataMember(Name = "user")]
		public User? User { get; set; }

		///<summary>user_agent</summary>
		[JsonPropertyName("user_agent"), DataMember(Name = "user_agent")]
		public UserAgent? UserAgent { get; set; }

		///<summary>vlan</summary>
		[JsonPropertyName("vlan"), DataMember(Name = "vlan")]
		public Vlan? Vlan { get; set; }

		///<summary>volume</summary>
		[JsonPropertyName("volume"), DataMember(Name = "volume")]
		public Volume? Volume { get; set; }

		///<summary>vulnerability</summary>
		[JsonPropertyName("vulnerability"), DataMember(Name = "vulnerability")]
		public Vulnerability? Vulnerability { get; set; }

		///<summary>x509</summary>
		[JsonPropertyName("x509"), DataMember(Name = "x509")]
		public X509? X509 { get; set; }

		/// <summary>
		/// Copies every top level field of <paramref name="prepared"/> that is set (not <c>null</c>) onto this document,
		/// replacing what this document has there. A field that is not set on <paramref name="prepared"/> is left alone.
		/// <para>The nested objects are assigned, not copied: they are shared with <paramref name="prepared"/>.</para>
		/// <para>Generated from the ECS specification, so it covers every top level field, including the ones added by a later ECS version.</para>
		/// </summary>
		public void OverlayWith(EcsDocument prepared)
		{
			if (prepared.Timestamp != null) Timestamp = prepared.Timestamp;
			if (prepared.Labels != null) Labels = prepared.Labels;
			if (prepared.Message != null) Message = prepared.Message;
			if (prepared.Tags != null) Tags = prepared.Tags;
			if (prepared.SpanId != null) SpanId = prepared.SpanId;
			if (prepared.TraceId != null) TraceId = prepared.TraceId;
			if (prepared.TransactionId != null) TransactionId = prepared.TransactionId;
			if (prepared.Metadata != null) Metadata = prepared.Metadata;
			if (prepared.Agent != null) Agent = prepared.Agent;
			if (prepared.As != null) As = prepared.As;
			if (prepared.Client != null) Client = prepared.Client;
			if (prepared.Cloud != null) Cloud = prepared.Cloud;
			if (prepared.CodeSignature != null) CodeSignature = prepared.CodeSignature;
			if (prepared.Container != null) Container = prepared.Container;
			if (prepared.DataStream != null) DataStream = prepared.DataStream;
			if (prepared.Destination != null) Destination = prepared.Destination;
			if (prepared.Device != null) Device = prepared.Device;
			if (prepared.Dll != null) Dll = prepared.Dll;
			if (prepared.Dns != null) Dns = prepared.Dns;
			if (prepared.Ecs != null) Ecs = prepared.Ecs;
			if (prepared.Elf != null) Elf = prepared.Elf;
			if (prepared.Email != null) Email = prepared.Email;
			if (prepared.Entity != null) Entity = prepared.Entity;
			if (prepared.Error != null) Error = prepared.Error;
			if (prepared.Event != null) Event = prepared.Event;
			if (prepared.Faas != null) Faas = prepared.Faas;
			if (prepared.File != null) File = prepared.File;
			if (prepared.GenAi != null) GenAi = prepared.GenAi;
			if (prepared.Geo != null) Geo = prepared.Geo;
			if (prepared.Group != null) Group = prepared.Group;
			if (prepared.Hash != null) Hash = prepared.Hash;
			if (prepared.Host != null) Host = prepared.Host;
			if (prepared.Http != null) Http = prepared.Http;
			if (prepared.Interface != null) Interface = prepared.Interface;
			if (prepared.Log != null) Log = prepared.Log;
			if (prepared.Macho != null) Macho = prepared.Macho;
			if (prepared.Network != null) Network = prepared.Network;
			if (prepared.Observer != null) Observer = prepared.Observer;
			if (prepared.Orchestrator != null) Orchestrator = prepared.Orchestrator;
			if (prepared.Organization != null) Organization = prepared.Organization;
			if (prepared.Os != null) Os = prepared.Os;
			if (prepared.Package != null) Package = prepared.Package;
			if (prepared.Pe != null) Pe = prepared.Pe;
			if (prepared.Process != null) Process = prepared.Process;
			if (prepared.Registry != null) Registry = prepared.Registry;
			if (prepared.Related != null) Related = prepared.Related;
			if (prepared.Risk != null) Risk = prepared.Risk;
			if (prepared.Rule != null) Rule = prepared.Rule;
			if (prepared.Server != null) Server = prepared.Server;
			if (prepared.Service != null) Service = prepared.Service;
			if (prepared.Source != null) Source = prepared.Source;
			if (prepared.Threat != null) Threat = prepared.Threat;
			if (prepared.Tls != null) Tls = prepared.Tls;
			if (prepared.Url != null) Url = prepared.Url;
			if (prepared.User != null) User = prepared.User;
			if (prepared.UserAgent != null) UserAgent = prepared.UserAgent;
			if (prepared.Vlan != null) Vlan = prepared.Vlan;
			if (prepared.Volume != null) Volume = prepared.Volume;
			if (prepared.Vulnerability != null) Vulnerability = prepared.Vulnerability;
			if (prepared.X509 != null) X509 = prepared.X509;
		}
	}
}
