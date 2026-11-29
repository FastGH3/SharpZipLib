// GZipOutputStream.cs
//
// Copyright (C) 2001 Mike Krueger
//
// This file was translated from java, it was part of the GNU Classpath
// Copyright (C) 2001 Free Software Foundation, Inc.
//
// This program is free software; you can redistribute it and/or
// modify it under the terms of the GNU General Public License
// as published by the Free Software Foundation; either version 2
// of the License, or (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program; if not, write to the Free Software
// Foundation, Inc., 59 Temple Place - Suite 330, Boston, MA  02111-1307, USA.
//
// Linking this library statically or dynamically with other modules is
// making a combined work based on this library.  Thus, the terms and
// conditions of the GNU General Public License cover the whole
// combination.
// 
// As a special exception, the copyright holders of this library give you
// permission to link this library with independent modules to produce an
// executable, regardless of the license terms of these independent
// modules, and to copy and distribute the resulting executable under
// terms of your choice, provided that you also meet, for each linked
// independent module, the terms and conditions of the license of that
// module.  An independent module is a module which is not derived from
// or based on this library.  If you modify this library, you may extend
// this exception to your version of the library, but you are not
// obligated to do so.  If you do not wish to do so, delete this
// exception statement from your version.

using System;
using System.IO;
using System.IO.Compression;

namespace ICSharpCode.SharpZipLib.GZip
{
	/// <summary>
	/// Writes a GZIP stream (RFC 1952) using <see cref="GZipStream"/>.
	/// The header is written on the first <see cref="Write"/>, not in the constructor,
	/// so the stream can sit in front of an HTTP response until there is a body.
	/// </summary>
	public class GZipOutputStream : Stream
	{
		// Valid empty member: 10-byte header, empty raw deflate block, CRC32 0, ISIZE 0.
		// GZipStream itself writes nothing when Close is called before any Write.
		static readonly byte[] EmptyMember = new byte[] {
			0x1f, 0x8b, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xff,
			0x03, 0x00,
			0x00, 0x00, 0x00, 0x00,
			0x00, 0x00, 0x00, 0x00
		};

		Stream baseOutputStream;
		GZipStream gzip;
		bool isStreamOwner = true;
		bool finished;
		bool closed;
		int level = 6;

		/// <summary>
		/// Creates a GzipOutputStream with the default buffer size
		/// </summary>
		/// <param name="baseOutputStream">The stream to write compressed data to</param>
		public GZipOutputStream(Stream baseOutputStream)
			: this(baseOutputStream, 4096)
		{
		}

		/// <summary>
		/// Creates a GZipOutputStream with the specified buffer size
		/// </summary>
		/// <param name="baseOutputStream">The stream to write compressed data to</param>
		/// <param name="size">Size of the buffer to use</param>
		public GZipOutputStream(Stream baseOutputStream, int size)
		{
			if (baseOutputStream == null) {
				throw new ArgumentNullException("baseOutputStream");
			}
			if (!baseOutputStream.CanWrite) {
				throw new ArgumentException("Must support writing", "baseOutputStream");
			}
			if (size < 512) {
				throw new ArgumentOutOfRangeException("size");
			}

			this.baseOutputStream = baseOutputStream;
		}

		/// <summary>
		/// Get/set flag indicating ownership of the underlying stream.
		/// When the flag is true <see cref="Close"/> will close the underlying stream also.
		/// </summary>
		public bool IsStreamOwner
		{
			get { return isStreamOwner; }
			set { isStreamOwner = value; }
		}

		/// <summary>
		/// Sets the active compression level (1-9). The level is recorded.
		/// GZipStream on this runtime compresses at its default level.
		/// </summary>
		/// <param name="level">The compression level to set.</param>
		public void SetLevel(int level)
		{
			if (level < 1 || level > 9) {
				throw new ArgumentOutOfRangeException("level");
			}
			this.level = level;
		}

		/// <summary>
		/// Get the current compression level.
		/// </summary>
		/// <returns>The current compression level.</returns>
		public int GetLevel()
		{
			return level;
		}

		/// <summary>
		/// Finish compression and write any footer information required to stream
		/// </summary>
		public void Finish()
		{
			if (finished) {
				return;
			}
			finished = true;

			if (gzip != null) {
				gzip.Close();
				gzip = null;
			} else {
				baseOutputStream.Write(EmptyMember, 0, EmptyMember.Length);
			}
		}

		/// <summary>Gets a value indicating whether the stream supports reading. Always false.</summary>
		public override bool CanRead { get { return false; } }

		/// <summary>Gets a value indicating whether the stream supports seeking. Always false.</summary>
		public override bool CanSeek { get { return false; } }

		/// <summary>Gets a value indicating whether the stream supports writing.</summary>
		public override bool CanWrite { get { return baseOutputStream != null && baseOutputStream.CanWrite; } }

		/// <summary>Gets the length of the underlying stream.</summary>
		public override long Length
		{
			get { return baseOutputStream.Length; }
		}

		/// <summary>Gets the position in the underlying stream. Setting the position is not supported.</summary>
		public override long Position
		{
			get { return baseOutputStream.Position; }
			set { throw new NotSupportedException("Position property not supported"); }
		}

		/// <summary>Seeking is not supported.</summary>
		public override long Seek(long offset, SeekOrigin origin)
		{
			throw new NotSupportedException("GZipOutputStream Seek not supported");
		}

		/// <summary>SetLength is not supported.</summary>
		public override void SetLength(long value)
		{
			throw new NotSupportedException("GZipOutputStream SetLength not supported");
		}

		/// <summary>Reading is not supported.</summary>
		public override int Read(byte[] buffer, int offset, int count)
		{
			throw new NotSupportedException("GZipOutputStream Read not supported");
		}

		/// <summary>Flushes the compressor and the underlying stream.</summary>
		public override void Flush()
		{
			if (gzip != null) {
				gzip.Flush();
			}
			baseOutputStream.Flush();
		}

		/// <summary>Writes uncompressed bytes to the gzip stream.</summary>
		public override void Write(byte[] buffer, int offset, int count)
		{
			if (finished || closed) {
				throw new InvalidOperationException("Write not permitted in current state");
			}
			if (buffer == null) {
				throw new ArgumentNullException("buffer");
			}
			if (offset < 0 || count < 0 || offset + count > buffer.Length) {
				throw new ArgumentOutOfRangeException("count");
			}
			if (count == 0) {
				return;
			}

			if (gzip == null) {
				gzip = new GZipStream(baseOutputStream, CompressionMode.Compress, true);
			}
			gzip.Write(buffer, offset, count);
		}

		/// <summary>
		/// Finishes the gzip member and, when <see cref="IsStreamOwner"/> is true, closes the underlying stream.
		/// </summary>
		public override void Close()
		{
			if (closed) {
				return;
			}
			closed = true;
			try {
				Finish();
			}
			finally {
				if (isStreamOwner && baseOutputStream != null) {
					baseOutputStream.Close();
				}
			}
		}
	}
}
