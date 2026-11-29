// Inflater.cs
//
// Copyright (C) 2001 Mike Krueger
// Copyright (C) 2004 John Reilly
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

using ICSharpCode.SharpZipLib.Checksums;

namespace ICSharpCode.SharpZipLib.Zip.Compression
{
	/// <summary>
	/// Inflater is used to decompress data that has been compressed according
	/// to the "deflate" standard described in RFC 1951.
	/// Decompression is performed by <see cref="DeflateStream"/>. Bytes that
	/// follow the deflate stream stay available through <see cref="RemainingInput"/>,
	/// which zip and gzip need in order to read the next header.
	/// </summary>
	public class Inflater
	{
		/// <summary>
		/// Thrown by the input queue when DeflateStream asks for a byte we do not have yet.
		/// Returning 0 would look like end-of-stream to DeflateStream.
		/// </summary>
		sealed class NeedInputException : Exception
		{
		}

		/// <summary>
		/// Compressed bytes waiting for DeflateStream. Read returns one byte so a
		/// finished stream does not swallow the following zip or gzip bytes.
		/// A larger read that then throws drops inflated bytes without reporting
		/// how many were produced.
		/// </summary>
		sealed class ByteQueue : Stream
		{
			byte[] data = new byte[4096];
			int readPos;
			int writePos;

			public int Available
			{
				get { return writePos - readPos; }
			}

			public void Clear()
			{
				readPos = 0;
				writePos = 0;
			}

			public void Add(byte[] buffer, int offset, int count)
			{
				Ensure(count);
				Buffer.BlockCopy(buffer, offset, data, writePos, count);
				writePos += count;
			}

			public int Take()
			{
				if (readPos >= writePos) {
					throw new NeedInputException();
				}
				return data[readPos++];
			}

			void Ensure(int count)
			{
				if (readPos > 0 && writePos + count > data.Length) {
					int pending = Available;
					Buffer.BlockCopy(data, readPos, data, 0, pending);
					readPos = 0;
					writePos = pending;
				}
				if (writePos + count > data.Length) {
					int size = data.Length;
					while (writePos + count > size) {
						size *= 2;
					}
					byte[] grown = new byte[size];
					Buffer.BlockCopy(data, readPos, grown, 0, Available);
					writePos = Available;
					readPos = 0;
					data = grown;
				}
			}

			public override int Read(byte[] buffer, int offset, int count)
			{
				if (count <= 0) {
					return 0;
				}
				if (readPos >= writePos) {
					throw new NeedInputException();
				}
				buffer[offset] = data[readPos++];
				return 1;
			}

			public override bool CanRead { get { return true; } }
			public override bool CanSeek { get { return false; } }
			public override bool CanWrite { get { return false; } }
			public override long Length { get { throw new NotSupportedException(); } }
			public override long Position
			{
				get { return readPos; }
				set { throw new NotSupportedException(); }
			}
			public override void Flush() { }
			public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
			public override void SetLength(long value) { throw new NotSupportedException(); }
			public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
		}

		#region Instance Fields
		bool noHeader;
		bool headerDone;
		bool footerDone;
		bool rawDone;
		ByteQueue input;
		DeflateStream raw;
		Adler32 adler;
		byte[] one = new byte[1];
		long pushed;
		long totalOut;
		#endregion

		#region Constructors
		/// <summary>
		/// Creates a new inflater.
		/// </summary>
		public Inflater()
			: this(false)
		{
		}

		/// <summary>
		/// Creates a new inflater.
		/// </summary>
		/// <param name="noHeader">
		/// True if no RFC1950 zlib header and footer are expected.
		/// This is used for GZIP and PKZIP where those wrappers are omitted.
		/// </param>
		public Inflater(bool noHeader)
		{
			this.noHeader = noHeader;
			headerDone = noHeader;
			footerDone = noHeader;
			input = new ByteQueue();
			adler = new Adler32();
		}
		#endregion

		/// <summary>
		/// Resets the inflater so that a new stream can be decompressed.
		/// </summary>
		public void Reset()
		{
			if (raw != null) {
				DeflateStream stream = raw;
				raw = null;
				try {
					stream.Close();
				}
				catch (InvalidDataException) {
				}
				catch (IOException) {
				}
				catch (ObjectDisposedException) {
				}
			}

			input.Clear();
			adler.Reset();
			rawDone = false;
			headerDone = noHeader;
			footerDone = noHeader;
			pushed = 0;
			totalOut = 0;
		}

		/// <summary>
		/// Decodes a zlib block.
		/// </summary>
		public void SetDictionary(byte[] buffer)
		{
			SetDictionary(buffer, 0, buffer.Length);
		}

		/// <summary>
		/// Decodes a zlib block with a preset dictionary.
		/// DeflateStream cannot prime its window from a dictionary.
		/// </summary>
		public void SetDictionary(byte[] buffer, int index, int count)
		{
			throw new NotSupportedException("Preset dictionaries are not supported by DeflateStream.");
		}

		/// <summary>
		/// Sets the input.  This should only be called, if needsInput()
		/// returns true.
		/// </summary>
		/// <param name="buffer">the input.</param>
		public void SetInput(byte[] buffer)
		{
			SetInput(buffer, 0, buffer.Length);
		}

		/// <summary>
		/// Sets the input.  This should only be called, if needsInput()
		/// returns true.
		/// </summary>
		/// <param name="buffer">The source of input data</param>
		/// <param name="index">The index into buffer where the input starts.</param>
		/// <param name="count">The number of bytes of input to use.</param>
		/// <exception cref="System.InvalidOperationException">No input is needed.</exception>
		/// <exception cref="System.ArgumentOutOfRangeException">The index and/or count are wrong.</exception>
		public void SetInput(byte[] buffer, int index, int count)
		{
			if (buffer == null) {
				throw new ArgumentNullException("buffer");
			}
			if (index < 0 || count < 0 || index + count > buffer.Length) {
				throw new ArgumentOutOfRangeException("count");
			}
			if (count == 0) {
				return;
			}
			if (!IsNeedingInput) {
				throw new InvalidOperationException("No input is needed.");
			}

			input.Add(buffer, index, count);
			pushed += count;
		}

		/// <summary>
		/// Inflates the compressed stream to the output buffer.
		/// </summary>
		public int Inflate(byte[] buffer)
		{
			if (buffer == null) {
				throw new ArgumentNullException("buffer");
			}
			return Inflate(buffer, 0, buffer.Length);
		}

		/// <summary>
		/// Inflates the compressed stream to the output buffer.  If this
		/// returns 0, you should check, whether IsNeedingDictionary(),
		/// IsNeedingInput() or IsFinished() returns true, to determine why no
		/// further output is produced.
		/// </summary>
		/// <exception cref="System.FormatException">if deflated stream is invalid.</exception>
		public int Inflate(byte[] buffer, int offset, int count)
		{
			if (buffer == null) {
				throw new ArgumentNullException("buffer");
			}
			if (offset < 0 || count < 0 || offset + count > buffer.Length) {
				throw new ArgumentOutOfRangeException("count");
			}

			int produced = 0;
			try {
				while (produced < count && !rawDone) {
					if (!EnsureRaw()) {
						break;
					}

					int n = raw.Read(one, 0, 1);
					if (n == 0) {
						rawDone = true;
						break;
					}

					buffer[offset + produced] = one[0];
					produced++;
				}
			}
			catch (NeedInputException) {
			}
			catch (InvalidDataException ex) {
				throw new FormatException(ex.Message);
			}

			if (produced > 0) {
				adler.Update(buffer, offset, produced);
				totalOut += produced;
			}

			if (rawDone) {
				ConsumeFooter();
			}

			return produced;
		}

		bool EnsureRaw()
		{
			if (raw != null || rawDone) {
				return raw != null;
			}

			if (!headerDone) {
				if (input.Available < 2) {
					return false;
				}

				int cmf = input.Take();
				int flg = input.Take();
				if ((cmf & 0x0f) != 8 || ((cmf * 256 + flg) % 31) != 0) {
					throw new FormatException("Header checksum illegal");
				}
				if ((flg & 0x20) != 0) {
					throw new NotSupportedException("Preset dictionaries are not supported by DeflateStream.");
				}
				headerDone = true;
			}

			raw = new DeflateStream(input, CompressionMode.Decompress, true);
			return true;
		}

		void ConsumeFooter()
		{
			if (footerDone) {
				return;
			}
			if (input.Available < 4) {
				return;
			}

			int sum = (input.Take() << 24)
				| (input.Take() << 16)
				| (input.Take() << 8)
				| input.Take();
			footerDone = true;
			if (sum != (int)adler.Value) {
				throw new SharpZipBaseException("Adler chksum doesn't match: " + (int)adler.Value + " vs. " + sum);
			}
		}

		/// <summary>
		/// Returns true, if the input buffer is empty.
		/// You should then call setInput().
		/// NOTE: This method also returns true when the stream is finished.
		/// </summary>
		public bool IsNeedingInput
		{
			get {
				if (!headerDone) {
					return input.Available < 2;
				}
				if (rawDone && !footerDone) {
					return input.Available < 4;
				}
				return input.Available == 0;
			}
		}

		/// <summary>
		/// Returns true, if a preset dictionary is needed to inflate the input.
		/// </summary>
		public bool IsNeedingDictionary
		{
			get { return false; }
		}

		/// <summary>
		/// Returns true, if the inflater has finished.  This means, that no
		/// input is needed and no output can be produced.
		/// </summary>
		public bool IsFinished
		{
			get { return rawDone && footerDone; }
		}

		/// <summary>
		/// Gets the adler checksum of all uncompressed bytes returned by Inflate().
		/// </summary>
		public int Adler
		{
			get { return (int)adler.Value; }
		}

		/// <summary>
		/// Gets the total number of output bytes returned by Inflate().
		/// </summary>
		public long TotalOut
		{
			get { return totalOut; }
		}

		/// <summary>
		/// Gets the total number of processed compressed input bytes.
		/// </summary>
		public long TotalIn
		{
			get { return pushed - RemainingInput; }
		}

		/// <summary>
		/// Gets the number of unprocessed input bytes.  Useful, if the end of the
		/// stream is reached and you want to further process the bytes after
		/// the deflate stream.
		/// </summary>
		public int RemainingInput
		{
			get { return input.Available; }
		}
	}
}
