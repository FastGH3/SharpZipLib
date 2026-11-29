// GzipInputStream.cs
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
	/// Decompresses a GZIP stream (RFC 1952) using <see cref="GZipStream"/>.
	/// </summary>
	public class GZipInputStream : Stream
	{
		Stream baseInputStream;
		GZipStream gzip;
		bool isStreamOwner = true;
		bool closed;
		bool validated;
		long startPosition;

		/// <summary>
		/// Creates a GZipInputStream with the default buffer size
		/// </summary>
		/// <param name="baseInputStream">The stream to read compressed data from (in GZIP format)</param>
		public GZipInputStream(Stream baseInputStream)
			: this(baseInputStream, 4096)
		{
		}

		/// <summary>
		/// Creates a GZIPInputStream with the specified buffer size
		/// </summary>
		/// <param name="baseInputStream">The stream to read compressed data from (in GZIP format)</param>
		/// <param name="size">Size of the buffer to use</param>
		public GZipInputStream(Stream baseInputStream, int size)
		{
			if (baseInputStream == null) {
				throw new ArgumentNullException("baseInputStream");
			}
			if (size <= 0) {
				throw new ArgumentOutOfRangeException("size");
			}
			if (!baseInputStream.CanRead) {
				throw new ArgumentException("Must support reading", "baseInputStream");
			}

			this.baseInputStream = baseInputStream;
		}

		/// <summary>
		/// Get/set flag indicating ownership of underlying stream.
		/// When the flag is true <see cref="Close"/> will close the underlying stream also.
		/// </summary>
		public bool IsStreamOwner
		{
			get { return isStreamOwner; }
			set { isStreamOwner = value; }
		}

		/// <summary>Gets a value indicating whether the stream supports reading.</summary>
		public override bool CanRead { get { return baseInputStream != null && baseInputStream.CanRead; } }

		/// <summary>Gets a value indicating whether the stream supports seeking. Always false.</summary>
		public override bool CanSeek { get { return false; } }

		/// <summary>Gets a value indicating whether the stream supports writing. Always false.</summary>
		public override bool CanWrite { get { return false; } }

		/// <summary>Gets the length of the underlying stream.</summary>
		public override long Length
		{
			get { return baseInputStream.Length; }
		}

		/// <summary>Gets the position in the underlying stream. Setting the position is not supported.</summary>
		public override long Position
		{
			get { return baseInputStream.Position; }
			set { throw new NotSupportedException("GZipInputStream Position not supported"); }
		}

		/// <summary>Flushes the underlying stream.</summary>
		public override void Flush()
		{
			baseInputStream.Flush();
		}

		/// <summary>Seeking is not supported.</summary>
		public override long Seek(long offset, SeekOrigin origin)
		{
			throw new NotSupportedException("Seek not supported");
		}

		/// <summary>SetLength is not supported.</summary>
		public override void SetLength(long value)
		{
			throw new NotSupportedException("GZipInputStream SetLength not supported");
		}

		/// <summary>Writing is not supported.</summary>
		public override void Write(byte[] buffer, int offset, int count)
		{
			throw new NotSupportedException("GZipInputStream Write not supported");
		}

		/// <summary>
		/// Reads uncompressed data into an array of bytes
		/// </summary>
		public override int Read(byte[] buffer, int offset, int count)
		{
			if (closed) {
				throw new InvalidOperationException("Closed");
			}
			if (buffer == null) {
				throw new ArgumentNullException("buffer");
			}
			if (offset < 0 || count < 0 || offset + count > buffer.Length) {
				throw new ArgumentOutOfRangeException("count");
			}
			if (count == 0) {
				return 0;
			}

			if (gzip == null) {
				startPosition = baseInputStream.CanSeek ? baseInputStream.Position : -1;
				gzip = new GZipStream(baseInputStream, CompressionMode.Decompress, true);
			}

			int read;
			try {
				read = gzip.Read(buffer, offset, count);
			}
			catch (InvalidDataException ex) {
				throw new GZipException(ex.Message);
			}

			if (read > 0) {
				validated = true;
				return read;
			}

			// A real empty member advances the base stream. A zero-length source does not.
			if (!validated) {
				bool advanced = baseInputStream.CanSeek && baseInputStream.Position != startPosition;
				if (!advanced) {
					throw new GZipException("EOS reading GZIP header");
				}
				validated = true;
			}
			return 0;
		}

		/// <summary>
		/// Closes this stream and, when <see cref="IsStreamOwner"/> is true, the underlying stream.
		/// </summary>
		public override void Close()
		{
			if (closed) {
				return;
			}
			closed = true;
			if (gzip != null) {
				try {
					gzip.Close();
				}
				catch (InvalidDataException) {
				}
				catch (IOException) {
				}
				gzip = null;
			}
			if (isStreamOwner && baseInputStream != null) {
				baseInputStream.Close();
			}
		}
	}
}
